import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { ApiError } from '../lib/api'
import { useGameSystem, useGameSystems } from '../lib/gameSystems'
import {
  addEntry,
  addForce,
  attachEntry,
  embarkEntry,
  deleteList,
  detachmentNames,
  entryFields,
  removeEntry,
  removeForce,
  renameForce,
  reorderEntries,
  setListRulesPacks,
  setWarlord,
  updateEntry,
  updateList,
  type ArmyList,
  type EntryFields,
  type ListEntry,
} from '../lib/lists'
import { createPreset, deletePreset, getPresets, type UnitPreset } from '../lib/presets'
import {
  checkRulesPacks,
  forDetachments,
  forMode,
  getRulesPacks,
  mergePacks,
  packKey,
  type PackDetachment,
  type PackWarning,
  type RulesPack,
} from '../lib/rulesPacks'
import { useTour } from '../onboarding/TourContext'
import { useToast } from '../ui/Toast'
import { OverflowMenu } from '../ui/OverflowMenu'
import { listToText } from './exportList'
import { PlayView } from './PlayView'
import { PrintView } from '../print/PrintView'
import { UnitForm, type UnitFormResult } from './UnitForm'
import { RulesPackEditor } from './RulesPackEditor'
import { OTHER_DETACHMENT, PackDetachmentCard } from './PackDetachmentCard'
import { entryTree, itemEntries, itemIds, type EntryItem } from './entryTree'
import { AiTags } from '../ui/AiTags'
import './datasheet.css'

interface Props {
  initial: ArmyList
  onBack: () => void
  onDeleted: () => void
}

interface DetachmentDraft {
  name: string
  points: string
  rules: string
  // Typed in rather than picked from the list's packs.
  custom?: boolean
}

interface Details {
  name: string
  gameSystemKey: string
  factionName: string
  detachments: DetachmentDraft[]
  pointsLimit: string
  notes: string
  gameMode: string
}

const blankDetachment: DetachmentDraft = { name: '', points: '', rules: '' }

// A list always shows at least one detachment to fill in.
const detailsOf = (l: ArmyList): Details => ({
  name: l.name,
  gameSystemKey: l.gameSystemKey,
  factionName: l.factionName,
  detachments: l.detachments.length
    ? l.detachments.map((d) => ({ name: d.name, points: d.points?.toString() ?? '', rules: d.rules ?? '' }))
    : [blankDetachment],
  pointsLimit: l.pointsLimit?.toString() ?? '',
  notes: l.notes ?? '',
  gameMode: l.gameMode ?? '',
})

// The save key and request ignore the draft-only custom flag.
const savedKey = (d: Details) => JSON.stringify({ ...d, detachments: d.detachments.map(({ custom: _, ...x }) => x) })

const toNumber = (s: string) => {
  const n = parseInt(s, 10)
  return Number.isNaN(n) ? null : n
}

const sumPoints = (entries: ListEntry[]) => entries.reduce((n, x) => n + x.cost, 0)

// The unit form: adding into a section, or editing an entry.
type FormState = { mode: 'add'; forceId: string } | { mode: 'edit'; entry: ListEntry }

// A freeform list editor: units are typed in by hand, like a paper list.
export function ListBuilder({ initial, onBack, onDeleted }: Props) {
  const { notify } = useTour()
  const toast = useToast()
  const [list, setList] = useState<ArmyList>(initial)
  const systems = useGameSystems()
  const system = useGameSystem(list.gameSystemKey)
  const [details, setDetails] = useState<Details>(() => detailsOf(initial))
  const [busy, setBusy] = useState(false)
  const [form, setForm] = useState<FormState | null>(null)
  const [presets, setPresets] = useState<UnitPreset[]>([])
  const [packs, setPacks] = useState<RulesPack[]>([])
  // The pack being edited; an empty object makes a new one.
  const [packEditor, setPackEditor] = useState<{ pack?: RulesPack } | null>(null)
  const [showPlay, setShowPlay] = useState(false)
  const [showPrint, setShowPrint] = useState(false)
  const [showDetails, setShowDetails] = useState(false)
  const [highlightId, setHighlightId] = useState<string | null>(null)
  const [renamingForce, setRenamingForce] = useState<{ id: string; name: string } | null>(null)
  const lastSaved = useRef(savedKey(detailsOf(initial)))
  const nameRef = useRef<HTMLTextAreaElement>(null)

  // Grows the name field to fit its wrapped text.
  useLayoutEffect(() => {
    const el = nameRef.current
    if (!el) return
    const fit = () => {
      el.style.height = 'auto'
      el.style.height = `${el.scrollHeight + el.offsetHeight - el.clientHeight}px`
    }
    fit()
    void document.fonts?.ready.then(fit)
    window.addEventListener('resize', fit)
    return () => window.removeEventListener('resize', fit)
  }, [details.name])

  useEffect(() => {
    getPresets(list.gameSystemKey)
      .then(setPresets)
      .catch(() => setPresets([]))
  }, [list.gameSystemKey])

  useEffect(() => {
    getRulesPacks(list.gameSystemKey)
      .then(setPacks)
      .catch(() => setPacks([]))
  }, [list.gameSystemKey])

  // The server's comparison of the list with its packs, refreshed after each change.
  const [packWarnings, setPackWarnings] = useState<PackWarning[]>([])
  const packStamp = `${list.updatedAt}|${list.rulesPackIds.join(',')}|${packs.map((p) => p.updatedAt).join(',')}`
  useEffect(() => {
    if (list.rulesPackIds.length === 0) {
      setPackWarnings([])
      return
    }
    let live = true
    checkRulesPacks(list.id)
      .then((c) => live && setPackWarnings(c.warnings.filter((w) => w.kind !== 'pack-only')))
      .catch(() => live && setPackWarnings([]))
    return () => {
      live = false
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [packStamp])

  const tree = useMemo(() => entryTree(list), [list])
  const over = list.pointsLimit != null && list.total > list.pointsLimit
  const multiSection = list.forces.length > 1

  async function run(action: () => Promise<ArmyList>): Promise<ArmyList | null> {
    setBusy(true)
    try {
      const next = await action()
      setList(next)
      return next
    } catch (err) {
      toast.push(err instanceof ApiError ? err.message : 'Something went wrong.', 'error')
      return null
    } finally {
      setBusy(false)
    }
  }

  // Saves the list-level fields when any changed since the last save.
  async function saveDetails(next: Details = details) {
    const key = savedKey(next)
    if (key === lastSaved.current) return
    lastSaved.current = key
    const saved = await run(() =>
      updateList(list.id, {
        name: next.name,
        gameSystemKey: next.gameSystemKey,
        factionName: next.factionName,
        detachments: next.detachments.map((d) => ({ name: d.name, points: toNumber(d.points), rules: d.rules || null })),
        pointsLimit: toNumber(next.pointsLimit),
        notes: next.notes,
        gameMode: next.gameMode,
      }),
    )
    if (saved && saved.name !== next.name) {
      // A blank name falls back to the server default.
      setDetails((d) => ({ ...d, name: saved.name }))
    }
  }

  function flashEntry(id: string) {
    setHighlightId(id)
    requestAnimationFrame(() =>
      document.querySelector(`[data-entry-id="${id}"]`)?.scrollIntoView({ block: 'center', behavior: 'smooth' }),
    )
    window.setTimeout(() => setHighlightId((cur) => (cur === id ? null : cur)), 1600)
  }

  // Adds an entry and returns its id, found by diffing the entry ids.
  async function addAndFind(fields: EntryFields): Promise<{ list: ArmyList; id: string } | null> {
    const before = new Set(list.entries.map((e) => e.id))
    const next = await run(() => addEntry(list.id, fields))
    const id = next?.entries.find((e) => !before.has(e.id))?.id
    return next && id ? { list: next, id } : null
  }

  async function submitForm(result: UnitFormResult, addAnother: boolean): Promise<boolean> {
    if (!form) return false
    let id: string
    let current: ArmyList
    if (form.mode === 'add') {
      const added = await addAndFind(result.fields)
      if (!added) return false
      id = added.id
      current = added.list
      notify('entry-added')
    } else {
      const next = await run(() => updateEntry(list.id, form.entry.id, result.fields))
      if (!next) return false
      id = form.entry.id
      current = next
    }

    const entry = current.entries.find((e) => e.id === id)
    if (entry && entry.isWarlord !== result.warlord) {
      await run(() => setWarlord(list.id, id, result.warlord))
    }
    if (entry && entry.attachedToEntryId !== result.attachTo) {
      await run(() => attachEntry(list.id, id, result.attachTo))
    }
    if (result.embarkIn !== undefined) {
      await run(() => embarkEntry(list.id, id, result.embarkIn ?? null))
    }

    if (!addAnother) setForm(null)
    flashEntry(id)
    return true
  }

  async function duplicate(e: ListEntry) {
    const added = await addAndFind({ ...entryFields(e) })
    if (added) flashEntry(added.id)
  }

  async function removeWithUndo(e: ListEntry) {
    const next = await run(() => removeEntry(list.id, e.id))
    if (!next) return
    setForm(null)
    toast.push(`Removed ${e.name}.`, 'info', {
      label: 'Undo',
      onClick: () =>
        void (async () => {
          const added = await addAndFind(entryFields(e))
          if (added) flashEntry(added.id)
        })(),
    })
  }

  // Moves a top-level item (with anything attached to it or aboard it) up or
  // down within its section, then saves the full order.
  async function move(forceId: string, index: number, delta: -1 | 1) {
    const sections = tree.sections.map((s) => ({ ...s, items: [...s.items] }))
    const section = sections.find((s) => s.force.id === forceId)
    if (!section) return
    const target = index + delta
    if (target < 0 || target >= section.items.length) return
    ;[section.items[index], section.items[target]] = [section.items[target], section.items[index]]
    const ids = sections.flatMap((s) => s.items.flatMap(itemIds))
    await run(() => reorderEntries(list.id, ids))
  }

  async function savePreset(name: string, fields: EntryFields) {
    try {
      const preset = await createPreset({
        gameSystemKey: list.gameSystemKey,
        name,
        unitName: fields.name,
        points: fields.points,
        modelCount: fields.modelCount,
        wargear: fields.wargear,
        enhancements: fields.enhancements,
        notes: fields.notes,
        datasheet: fields.datasheet,
      })
      setPresets((prev) =>
        [...prev.filter((p) => p.id !== preset.id), preset].sort((a, b) => a.name.localeCompare(b.name)),
      )
      toast.push(`Saved preset "${preset.name}".`, 'success')
    } catch (err) {
      toast.push(err instanceof ApiError ? err.message : 'Could not save the preset.', 'error')
    }
  }

  async function removePreset(id: string) {
    try {
      await deletePreset(id)
      setPresets((prev) => prev.filter((p) => p.id !== id))
    } catch {
      toast.push('Could not delete the preset.', 'error')
    }
  }

  async function addSection() {
    const name = prompt('Section name (e.g. Allies)')
    if (name === null) return
    await run(() => addForce(list.id, name))
  }

  async function commitRenameSection() {
    if (!renamingForce) return
    const { id, name } = renamingForce
    setRenamingForce(null)
    if (name.trim() && name !== list.forces.find((f) => f.id === id)?.name) {
      await run(() => renameForce(list.id, id, name))
    }
  }

  async function dropSection(forceId: string, name: string) {
    const count = list.entries.filter((e) => e.forceId === forceId).length
    const msg = count > 0 ? `Remove "${name}" and its ${count} ${count === 1 ? 'unit' : 'units'}?` : `Remove "${name}"?`
    if (confirm(msg)) await run(() => removeForce(list.id, forceId))
  }

  async function copyText() {
    try {
      await navigator.clipboard.writeText(listToText(list))
      toast.push('Copied the list to your clipboard.', 'success')
    } catch {
      toast.push('Could not copy to the clipboard.', 'error')
    }
  }

  function downloadText() {
    const blob = new Blob([listToText(list)], { type: 'text/plain' })
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = `${list.name.replace(/[\\/:*?"<>|]/g, '_').trim() || 'list'}.txt`
    document.body.appendChild(a)
    a.click()
    a.remove()
    URL.revokeObjectURL(url)
  }

  async function remove() {
    if (!confirm(`Delete "${list.name}"? This cannot be undone.`)) return
    try {
      await deleteList(list.id)
      onDeleted()
    } catch {
      toast.push('Could not delete the list.', 'error')
    }
  }

  const renderEntry = (e: ListEntry, variant: 'normal' | 'leader' | 'embedded') => {
    const meta = [
      e.modelCount != null ? `${e.modelCount} ${e.modelCount === 1 ? 'model' : 'models'}` : null,
      e.points != null || e.enhancements.length > 0 ? `${e.cost} pts` : null,
    ].filter(Boolean)
    const wargear = (e.wargear ?? '').split('\n').map((w) => w.trim()).filter(Boolean)
    return (
      <div
        className={`entry-row${variant === 'embedded' ? ' entry-embedded' : ''}${variant === 'leader' ? ' entry-leader' : ''}${highlightId === e.id ? ' flash' : ''}`}
        key={e.id}
        data-entry-id={e.id}
      >
        <div className="entry-main">
          <button type="button" className="entry-name entry-edit" onClick={() => setForm({ mode: 'edit', entry: e })}>
            {variant === 'embedded' && <span className="lead-marker" aria-hidden="true">↳ </span>}
            {e.name}
          </button>
          {meta.length > 0 && <div className="entry-each">{meta.join(' · ')}</div>}
          {wargear.length > 0 && (
            <ul className="entry-opts">
              {wargear.map((w, i) => (
                <li key={i}>{w}</li>
              ))}
            </ul>
          )}
          {(e.isWarlord || e.enhancements.length > 0) && (
            <div className="entry-badges">
              {e.isWarlord && <span className="badge-warlord">★ Warlord</span>}
              {e.enhancements.map((x, i) => (
                <span className="badge-enh" key={i}>{x.name}</span>
              ))}
            </div>
          )}
          {e.enhancements
            .filter((x) => x.text)
            .map((x, i) => (
              <p className="entry-enh-text" key={i}>
                <b>{x.name}:</b> {x.text}
              </p>
            ))}
          {e.notes && <div className="entry-note-text">{e.notes}</div>}
        </div>
        <button
          type="button"
          className="icon-btn dup-btn"
          onClick={() => void duplicate(e)}
          disabled={busy}
          aria-label={`Duplicate ${e.name}`}
          title="Duplicate"
        >
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
            <rect x="9" y="9" width="11" height="11" rx="2" />
            <path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1" />
          </svg>
        </button>
        <button
          type="button"
          className="icon-btn remove-btn"
          onClick={() => void removeWithUndo(e)}
          disabled={busy}
          aria-label={`Remove ${e.name}`}
        >
          ×
        </button>
      </div>
    )
  }

  // A unit on its own, or boxed with the units attached to it.
  const renderGroup = (item: EntryItem) => {
    if (item.attached.length === 0) return renderEntry(item.entry, 'normal')
    const pts = sumPoints([item.entry, ...item.attached])
    return (
      <div className="attached-unit">
        <div className="attached-head">
          <span className="attached-label">Attached unit</span>
          {pts > 0 && <span className="attached-pts">{pts} pts</span>}
        </div>
        {item.attached.map((a) => renderEntry(a, 'leader'))}
        {renderEntry(item.entry, 'embedded')}
      </div>
    )
  }

  const renderSection = (forceId: string) => {
    const section = tree.sections.find((s) => s.force.id === forceId)
    const items = section?.items ?? []
    if (items.length === 0) {
      return <p className="empty">No units here yet.</p>
    }
    return (
      <div className="custom-list">
        {items.map((item, i) => {
          const aboard = sumPoints(item.passengers.flatMap(itemEntries))
          const total = sumPoints(itemEntries(item))
          return (
            <div className="custom-item" key={item.entry.id}>
              <div className="reorder">
                <button
                  type="button"
                  className="reorder-btn"
                  onClick={() => void move(forceId, i, -1)}
                  disabled={busy || i === 0}
                  aria-label="Move up"
                >
                  ↑
                </button>
                <button
                  type="button"
                  className="reorder-btn"
                  onClick={() => void move(forceId, i, 1)}
                  disabled={busy || i === items.length - 1}
                  aria-label="Move down"
                >
                  ↓
                </button>
              </div>
              <div className="custom-body">
                {item.passengers.length > 0 ? (
                  <div className="transport-unit">
                    <div className="attached-head">
                      <span className="attached-label">Transport</span>
                      {total > 0 && <span className="attached-pts">{total} pts</span>}
                    </div>
                    {renderGroup(item)}
                    <div className="embarked-units">
                      <div className="embarked-head">
                        <span className="attached-label">Embarked</span>
                        {aboard > 0 && <span className="attached-pts">{aboard} pts</span>}
                      </div>
                      {item.passengers.map((p) => (
                        <div className="embarked-unit" key={p.entry.id}>
                          {renderGroup(p)}
                        </div>
                      ))}
                    </div>
                  </div>
                ) : (
                  renderGroup(item)
                )}
              </div>
            </div>
          )
        })}
      </div>
    )
  }

  const chosenPacks = list.rulesPackIds.map((id) => packs.find((p) => p.id === id)).filter((p): p is RulesPack => !!p)
  const otherPacks = packs.filter((p) => !list.rulesPackIds.includes(p.id))
  const packSet = mergePacks(chosenPacks)
  const listDetachmentNames = list.detachments.map((d) => d.name)
  const buildingRules = packSet.rules.filter(
    (r) => r.use === 'building' && forDetachments(r, listDetachmentNames) && forMode(r, list.gameMode),
  )
  const packModes = [
    ...new Set(
      chosenPacks.flatMap((p) => [
        ...p.rules.flatMap((r) => r.gameModes ?? []),
        ...p.stratagems.flatMap((s) => s.gameModes ?? []),
        ...p.enhancements.flatMap((e) => e.gameModes),
        ...p.detachments.flatMap((d) => d.gameModes),
      ]),
    ),
  ]

  const setPackIds = (ids: string[]) => run(() => setListRulesPacks(list.id, ids))
  const movePack = (i: number) => {
    const ids = [...list.rulesPackIds]
    ;[ids[i - 1], ids[i]] = [ids[i], ids[i - 1]]
    void setPackIds(ids)
  }

  function packSaved(pack: RulesPack) {
    const isNew = !packs.some((p) => p.id === pack.id)
    setPacks((all) => [...all.filter((p) => p.id !== pack.id), pack].sort((a, b) => a.name.localeCompare(b.name)))
    setPackEditor(null)
    if (isNew && list.rulesPackIds.length < 5) void setPackIds([...list.rulesPackIds, pack.id])
  }

  function packDeleted(id: string) {
    setPacks((all) => all.filter((p) => p.id !== id))
    setPackEditor(null)
    setList((l) => {
      const ids = l.rulesPackIds.filter((x) => x !== id)
      return { ...l, rulesPackIds: ids, rulesPackId: ids[0] ?? null }
    })
  }

  const subtitle = [system.name, list.factionName, detachmentNames(list)].filter(Boolean).join(' · ')

  const setDetachment = (i: number, patch: Partial<DetachmentDraft>) =>
    setDetails((d) => ({ ...d, detachments: d.detachments.map((x, j) => (j === i ? { ...x, ...patch } : x)) }))
  const changeDetachments = (detachments: DetachmentDraft[]) => {
    const next = { ...details, detachments }
    setDetails(next)
    void saveDetails(next)
  }

  // With declared detachments in its packs, a list picks from them and takes their points.
  const packDetachment = (name: string): PackDetachment | undefined =>
    packKey(name) ? packSet.detachments.find((x) => packKey(x.name) === packKey(name)) : undefined
  const fromPack = (d: DetachmentDraft) => packSet.detachments.length > 0 && !d.custom && (!d.name.trim() || !!packDetachment(d.name))
  const packPoints = (d: DetachmentDraft) => packDetachment(d.name)?.points?.toString() ?? ''
  const pickDetachment = (i: number, value: string) => {
    if (value === OTHER_DETACHMENT) {
      setDetachment(i, { name: '', points: '', rules: '', custom: true })
      return
    }
    const picked = packDetachment(value)
    changeDetachments(
      details.detachments.map((x, j) =>
        j === i ? { name: picked?.name ?? '', points: picked?.points?.toString() ?? '', rules: '' } : x,
      ),
    )
  }

  // Keeps picked detachments' points in step with their pack.
  const stalePoints = details.detachments.some((d) => fromPack(d) && !!d.name.trim() && d.points !== packPoints(d))
  useEffect(() => {
    if (!stalePoints) return
    changeDetachments(details.detachments.map((d) => (fromPack(d) && d.name.trim() ? { ...d, points: packPoints(d) } : d)))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [stalePoints])

  return (
    <section className="card builder-card">
      <div className="builder-bar">
        <div className="builder-id">
          <button type="button" className="tour-skip" onClick={onBack} style={{ textAlign: 'left' }}>
            ← All lists
          </button>
          <textarea
            ref={nameRef}
            className="builder-name"
            rows={1}
            value={details.name}
            onChange={(e) => setDetails((d) => ({ ...d, name: e.target.value.replace(/[\r\n]+/g, ' ') }))}
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault()
                e.currentTarget.blur()
              }
            }}
            onBlur={() => void saveDetails()}
            aria-label="List name"
            maxLength={120}
          />
          <span className="builder-faction">
            {subtitle}
            <AiTags read={list.aiRead} edited={list.aiEdited} />
          </span>
        </div>

        <div className="builder-meta">
          <div className="points-readout" data-tour="list-total">
            <div className={`pts${over ? ' over' : ''}`}>{list.total}</div>
            <span className="limit-label">{list.pointsLimit != null ? `of ${list.pointsLimit} pts` : 'pts'}</span>
          </div>
          <div className="lists-actions">
            <button type="button" className="btn" onClick={() => setShowDetails((v) => !v)} aria-expanded={showDetails}>
              Details
            </button>
            <OverflowMenu
              label="More list actions"
              items={[
                { label: 'Play view', onSelect: () => setShowPlay(true) },
                { label: 'Print sheets', onSelect: () => setShowPrint(true) },
                { label: 'Copy as text', onSelect: () => void copyText() },
                { label: 'Download .txt', onSelect: downloadText },
                { label: 'Add section', onSelect: () => void addSection() },
                { label: 'Delete list', danger: true, onSelect: () => void remove() },
              ]}
            />
          </div>
        </div>
      </div>

      {showDetails && (
        <div className="list-setup list-details">
          <div className="create-grid">
            <label className="setup-field">
              <span>Game system</span>
              <select
                value={details.gameSystemKey}
                onChange={(e) => {
                  const next = { ...details, gameSystemKey: e.target.value }
                  setDetails(next)
                  void saveDetails(next)
                }}
              >
                {systems.map((s) => (
                  <option key={s.key} value={s.key}>
                    {s.name}
                  </option>
                ))}
              </select>
            </label>
            <label className="setup-field">
              <span>Points limit</span>
              <input
                inputMode="numeric"
                value={details.pointsLimit}
                placeholder="None"
                onChange={(e) => setDetails((d) => ({ ...d, pointsLimit: e.target.value.replace(/[^0-9]/g, '') }))}
                onBlur={() => void saveDetails()}
              />
            </label>
            <label className="setup-field">
              <span>Faction</span>
              <input
                value={details.factionName}
                maxLength={200}
                onChange={(e) => setDetails((d) => ({ ...d, factionName: e.target.value }))}
                onBlur={() => void saveDetails()}
              />
            </label>
          </div>
          <div className="setup-field detachments-field">
            <span>{details.detachments.length > 1 ? `${system.detachmentLabel}s` : system.detachmentLabel}</span>
            {details.detachments.map((d, i) =>
              fromPack(d) ? (
                <PackDetachmentCard
                  key={i}
                  draft={d}
                  label={system.detachmentLabel}
                  options={packSet.detachments.filter(
                    (x) => packKey(x.name) === packKey(d.name) || (forMode(x, list.gameMode) && !details.detachments.some((o) => packKey(o.name) === packKey(x.name))),
                  )}
                  rules={packSet.rules
                    .filter((r) => r.use !== 'building' && !!packKey(d.name) && packKey(r.detachment) === packKey(d.name) && forMode(r, list.gameMode))
                    .map((r) => r.name)}
                  note={packDetachment(d.name)?.note ?? null}
                  onPick={(v) => pickDetachment(i, v)}
                  onRules={(rules) => setDetachment(i, { rules })}
                  onBlur={() => void saveDetails()}
                  onRemove={details.detachments.length > 1 ? () => changeDetachments(details.detachments.filter((_, j) => j !== i)) : null}
                />
              ) : (
                <div className="ds-card" key={i}>
                  <div className="ds-row">
                    <input
                      className="ds-grow"
                      value={d.name}
                      maxLength={200}
                      placeholder="Name"
                      aria-label={`${system.detachmentLabel} name`}
                      onChange={(e) => setDetachment(i, { name: e.target.value })}
                      onBlur={() => void saveDetails()}
                    />
                    <input
                      className="ds-pts"
                      inputMode="numeric"
                      value={d.points}
                      placeholder="Pts"
                      aria-label={`${system.detachmentLabel} points`}
                      onChange={(e) => setDetachment(i, { points: e.target.value.replace(/[^0-9]/g, '') })}
                      onBlur={() => void saveDetails()}
                    />
                    {packSet.detachments.length > 0 && (
                      <button
                        type="button"
                        className="link-button"
                        onClick={() =>
                          changeDetachments(details.detachments.map((x, j) => (j === i ? { name: '', points: '', rules: '' } : x)))
                        }
                      >
                        Pick
                      </button>
                    )}
                    {details.detachments.length > 1 && (
                      <button
                        type="button"
                        className="icon-btn ds-x"
                        aria-label={`Remove ${system.detachmentLabel.toLowerCase()}`}
                        onClick={() => changeDetachments(details.detachments.filter((_, j) => j !== i))}
                      >
                        ×
                      </button>
                    )}
                  </div>
                  <textarea
                    rows={3}
                    value={d.rules}
                    maxLength={4000}
                    placeholder="Rules (optional)"
                    aria-label={`${system.detachmentLabel} rules`}
                    onChange={(e) => setDetachment(i, { rules: e.target.value })}
                    onBlur={() => void saveDetails()}
                  />
                </div>
              ),
            )}
            {details.detachments.length < 10 && (
              <button
                type="button"
                className="link-button ds-add"
                onClick={() => setDetails((d) => ({ ...d, detachments: [...d.detachments, blankDetachment] }))}
              >
                + {system.detachmentLabel}
              </button>
            )}
          </div>
          <div className="setup-field">
            <span>{chosenPacks.length > 1 ? 'Rules packs' : 'Rules pack'}</span>
            {chosenPacks.map((p, i) => (
              <div className="pack-chip" key={p.id}>
                <span className="pack-chip-name">{p.name}</span>
                {i > 0 && (
                  <button type="button" className="icon-btn" aria-label={`Move ${p.name} up`} disabled={busy} onClick={() => movePack(i)}>
                    ↑
                  </button>
                )}
                <button type="button" className="btn" onClick={() => setPackEditor({ pack: p })}>
                  Edit
                </button>
                <button
                  type="button"
                  className="icon-btn"
                  aria-label={`Stop using ${p.name}`}
                  disabled={busy}
                  onClick={() => void setPackIds(list.rulesPackIds.filter((id) => id !== p.id))}
                >
                  ×
                </button>
              </div>
            ))}
            <div className="pack-field-row">
              {list.rulesPackIds.length < 5 && otherPacks.length > 0 && (
                <select
                  value=""
                  aria-label="Add a rules pack"
                  disabled={busy}
                  onChange={(e) => e.target.value && void setPackIds([...list.rulesPackIds, e.target.value])}
                >
                  <option value="">{chosenPacks.length > 0 ? 'Add another pack' : 'Pick a pack'}</option>
                  {otherPacks.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name}
                    </option>
                  ))}
                </select>
              )}
              <button type="button" className="btn" onClick={() => setPackEditor({})}>
                New
              </button>
            </div>
            <p className="pack-hint">
              Army rules, stratagems and turn reminders for the printed reference sheet.
              {chosenPacks.length > 1 && ' When two packs have the same item, the higher one prints.'}
            </p>
            {packWarnings.map((w, i) => (
              <p className="pack-hint pack-miss" key={i}>
                {w.message}
              </p>
            ))}
          </div>
          <label className="setup-field">
            <span>Game mode</span>
            <input
              value={details.gameMode}
              maxLength={40}
              list="game-modes"
              placeholder="Standard"
              onChange={(e) => setDetails((d) => ({ ...d, gameMode: e.target.value }))}
              onBlur={() => void saveDetails()}
            />
            <datalist id="game-modes">
              {packModes.map((m) => (
                <option key={m} value={m} />
              ))}
            </datalist>
            <p className="pack-hint">Pack items tagged with game modes print only for lists in one of them.</p>
          </label>
          <label className="setup-field">
            <span>Notes</span>
            <textarea
              rows={3}
              value={details.notes}
              maxLength={4000}
              onChange={(e) => setDetails((d) => ({ ...d, notes: e.target.value }))}
              onBlur={() => void saveDetails()}
            />
          </label>
        </div>
      )}

      {buildingRules.length > 0 && (
        <details className="panel build-rules">
          <summary>
            Army building <span className="li-points">{buildingRules.length}</span>
          </summary>
          {buildingRules.map((r, i) => (
            <div className="build-rule" key={i}>
              <h4>{r.name}</h4>
              {r.summary && <p className="pack-hint">{r.summary}</p>}
              {r.text && <p>{r.text}</p>}
              {r.steps.length > 0 && (
                <ol>
                  {r.steps.map((step, j) => (
                    <li key={j}>{step}</li>
                  ))}
                </ol>
              )}
              {r.rows.length > 0 && (
                <table>
                  {r.columns.length > 0 && (
                    <thead>
                      <tr>
                        {r.columns.map((c, j) => (
                          <th key={j}>{c}</th>
                        ))}
                      </tr>
                    </thead>
                  )}
                  <tbody>
                    {r.rows.map((row, j) => (
                      <tr key={j}>
                        {row.map((c, k) => (
                          <td key={k}>{c}</td>
                        ))}
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
              {r.note && <p className="pack-hint">{r.note}</p>}
            </div>
          ))}
        </details>
      )}

      <div className="panel panel-list">
        <div className="panel-head">
          <h3>Units</h3>
          <div className="panel-head-actions">
            <span className="li-points">
              {list.entries.length} {list.entries.length === 1 ? 'unit' : 'units'}
            </span>
            {list.entries.length > 0 && (
              <button type="button" className="play-btn" onClick={() => setShowPlay(true)}>
                <span aria-hidden="true">▶</span> Play view
              </button>
            )}
          </div>
        </div>
        <div className="unit-sections">
          {list.entries.length === 0 && !multiSection ? (
            <div className="empty empty-cta">
              <p>No units yet. Write in what you are bringing.</p>
            </div>
          ) : multiSection ? (
            list.forces.map((f) => (
              <section className="force-section" key={f.id}>
                <div className="force-section-head">
                  {renamingForce?.id === f.id ? (
                    <input
                      className="force-rename"
                      autoFocus
                      value={renamingForce.name}
                      maxLength={200}
                      aria-label="Section name"
                      onChange={(e) => setRenamingForce({ id: f.id, name: e.target.value })}
                      onBlur={() => void commitRenameSection()}
                      onKeyDown={(e) => {
                        if (e.key === 'Enter') e.currentTarget.blur()
                        else if (e.key === 'Escape') setRenamingForce(null)
                      }}
                    />
                  ) : (
                    <button
                      type="button"
                      className="force-name force-name-btn"
                      onClick={() => setRenamingForce({ id: f.id, name: f.name })}
                      title="Rename section"
                    >
                      {f.name}
                    </button>
                  )}
                  <span className="force-count">{list.entries.filter((e) => e.forceId === f.id).length}</span>
                  <button
                    type="button"
                    className="entry-edit-link"
                    onClick={() => setForm({ mode: 'add', forceId: f.id })}
                    disabled={busy}
                  >
                    + Add
                  </button>
                  <button
                    type="button"
                    className="entry-edit-link force-remove"
                    onClick={() => void dropSection(f.id, f.name)}
                    disabled={busy}
                  >
                    Remove
                  </button>
                </div>
                {renderSection(f.id)}
              </section>
            ))
          ) : (
            renderSection(list.forces[0]?.id ?? '')
          )}
        </div>
        <div className="add-unit-bar">
          <button
            type="button"
            className="btn btn-primary add-unit-btn"
            data-tour="add-unit"
            onClick={() => {
              setForm({ mode: 'add', forceId: list.forces[0]?.id ?? '' })
              notify('unit-form-opened')
            }}
            disabled={busy}
          >
            + Add {system.unitLabel.toLowerCase()}
          </button>
        </div>
      </div>

      {form && (
        <UnitForm
          key={form.mode === 'edit' ? form.entry.id : 'add'}
          list={list}
          entry={form.mode === 'edit' ? form.entry : undefined}
          defaultForceId={form.mode === 'add' ? form.forceId : form.entry.forceId}
          presets={presets}
          busy={busy}
          onSubmit={submitForm}
          onSavePreset={(name, fields) => void savePreset(name, fields)}
          onDeletePreset={(id) => void removePreset(id)}
          onDelete={form.mode === 'edit' ? () => void removeWithUndo(form.entry) : undefined}
          onClose={() => setForm(null)}
        />
      )}

      {showPlay && <PlayView list={list} onClose={() => setShowPlay(false)} />}
      {showPrint && <PrintView list={list} onClose={() => setShowPrint(false)} />}
      {packEditor && (
        <RulesPackEditor
          system={system}
          pack={packEditor.pack}
          detachments={list.detachments.map((d) => d.name).filter(Boolean)}
          onSaved={packSaved}
          onDeleted={packDeleted}
          onClose={() => setPackEditor(null)}
        />
      )}
    </section>
  )
}
