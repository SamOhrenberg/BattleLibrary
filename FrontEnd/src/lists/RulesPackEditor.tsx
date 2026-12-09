import { useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { ApiError } from '../lib/api'
import { splitKeywords } from '../lib/datasheet'
import type { GameSystem } from '../lib/gameSystems'
import {
  ANY_PHASE,
  createRulesPack,
  deleteRulesPack,
  updateRulesPack,
  phaseLabel,
  type PackDetachment,
  type PackEnhancement,
  type PackRule,
  type PackSource,
  type RulesPack,
  type RulesPackFields,
  type Stratagem,
} from '../lib/rulesPacks'
import { PhasePick, RemoveButton, Section } from './DatasheetEditor'
import './datasheet.css'

interface Props {
  system: GameSystem
  // Undefined makes a new pack.
  pack?: RulesPack
  // The list's detachment names, offered for rules and stratagems.
  detachments: string[]
  onSaved: (pack: RulesPack) => void
  onDeleted: (id: string) => void
  onClose: () => void
}

interface SourceDraft {
  sourceName: string
  sourceUrl: string
  sourceRetrieved: string
  sourceVersion: string
}

interface RuleDraft extends SourceDraft {
  name: string
  kind: string
  detachment: string
  summary: string
  phase: string
  text: string
  steps: string
  columns: string
  rows: string
  note: string
  usage: string
  building: boolean
  modes: string
}

interface StratagemDraft extends SourceDraft {
  name: string
  type: string
  cp: string
  detachment: string
  phases: string[]
  turn: string
  limit: string
  when: string
  target: string
  effect: string
  restrictions: string
  modes: string
}

interface DetachmentDraft extends SourceDraft {
  name: string
  points: string
  tags: string
  cantCombineWith: string
  modes: string
  note: string
}

interface EnhancementDraft extends SourceDraft {
  name: string
  points: string
  detachment: string
  bearer: string
  bearerKeywords: string
  effect: string
  upgrade: boolean
  modes: string
}

interface ChecklistDraft {
  phase: string
  text: string
  detachment: string
  gameModes: string[]
}

interface Draft extends SourceDraft {
  name: string
  legend: string
  rules: RuleDraft[]
  stratagems: StratagemDraft[]
  detachments: DetachmentDraft[]
  enhancements: EnhancementDraft[]
  checklist: ChecklistDraft[]
  lookup: string
}

const cells = (line: string) => line.split('|').map((c) => c.trim())
const lines = (text: string) => text.split('\n').map((l) => l.trim()).filter(Boolean)
const orNull = (s: string) => s.trim() || null

const toNumber = (s: string) => {
  const n = parseInt(s, 10)
  return Number.isNaN(n) ? null : n
}

const blankSource: SourceDraft = { sourceName: '', sourceUrl: '', sourceRetrieved: '', sourceVersion: '' }
const sourceDraft = (s: PackSource | null | undefined): SourceDraft => ({
  sourceName: s?.name ?? '',
  sourceUrl: s?.url ?? '',
  sourceRetrieved: s?.retrieved ?? '',
  sourceVersion: s?.version ?? '',
})
const sourceOf = (d: SourceDraft): PackSource | null => {
  const s = { name: orNull(d.sourceName), url: orNull(d.sourceUrl), retrieved: orNull(d.sourceRetrieved), version: orNull(d.sourceVersion) }
  return s.name || s.url || s.retrieved || s.version ? s : null
}
const hasSource = (d: SourceDraft) => sourceOf(d) !== null

const blankRule = (kind = ''): RuleDraft => ({
  name: '', kind, detachment: '', summary: '', phase: '', text: '', steps: '', columns: '', rows: '', note: '',
  usage: '', building: false, modes: '', ...blankSource,
})
const blankStratagem = (): StratagemDraft => ({
  name: '', type: '', cp: '', detachment: '', phases: [], turn: '', limit: '', when: '', target: '', effect: '', restrictions: '',
  modes: '', ...blankSource,
})
const blankDetachment = (): DetachmentDraft => ({ name: '', points: '', tags: '', cantCombineWith: '', modes: '', note: '', ...blankSource })
const blankEnhancement = (): EnhancementDraft => ({
  name: '', points: '', detachment: '', bearer: '', bearerKeywords: '', effect: '', upgrade: false, modes: '', ...blankSource,
})

function draftOf(pack: RulesPack | undefined): Draft {
  return {
    name: pack?.name ?? '',
    legend: pack?.legend ?? '',
    ...sourceDraft(pack?.source),
    rules: (pack?.rules ?? []).map((r) => ({
      name: r.name,
      kind: r.kind ?? '',
      detachment: r.detachment ?? '',
      summary: r.summary ?? '',
      phase: r.phase ?? '',
      text: r.text ?? '',
      steps: r.steps.join('\n'),
      columns: r.columns.join(' | '),
      rows: r.rows.map((row) => row.join(' | ')).join('\n'),
      note: r.note ?? '',
      usage: r.usage ?? '',
      building: r.use === 'building',
      modes: (r.gameModes ?? []).join(', '),
      ...sourceDraft(r.source),
    })),
    stratagems: (pack?.stratagems ?? []).map((s) => ({
      name: s.name,
      type: s.type ?? '',
      cp: s.cp ?? '',
      detachment: s.detachment ?? '',
      phases: s.phases && s.phases.length > 0 ? s.phases : s.phase ? [s.phase] : [],
      turn: s.turn ?? '',
      limit: s.limit ?? '',
      when: s.when ?? '',
      target: s.target ?? '',
      effect: s.effect ?? '',
      restrictions: s.restrictions ?? '',
      modes: (s.gameModes ?? []).join(', '),
      ...sourceDraft(s.source),
    })),
    detachments: (pack?.detachments ?? []).map((d) => ({
      name: d.name,
      points: d.points?.toString() ?? '',
      tags: d.tags.join(', '),
      cantCombineWith: d.cantCombineWith.join(', '),
      modes: d.gameModes.join(', '),
      note: d.note ?? '',
      ...sourceDraft(d.source),
    })),
    enhancements: (pack?.enhancements ?? []).map((e) => ({
      name: e.name,
      points: e.points?.toString() ?? '',
      detachment: e.detachment ?? '',
      bearer: e.bearer ?? '',
      bearerKeywords: e.bearerKeywords.join(', '),
      effect: e.effect ?? '',
      upgrade: e.upgrade,
      modes: e.gameModes.join(', '),
      ...sourceDraft(e.source),
    })),
    checklist: (pack?.checklist ?? []).map((c) => ({ phase: c.phase, text: c.text, detachment: c.detachment ?? '', gameModes: c.gameModes ?? [] })),
    lookup: (pack?.lookupKeywords ?? []).join(', '),
  }
}

function fieldsOf(d: Draft, system: GameSystem): RulesPackFields {
  const rules: PackRule[] = d.rules.map((r) => ({
    name: r.name.trim(),
    kind: orNull(r.kind),
    detachment: orNull(r.detachment),
    summary: orNull(r.summary),
    phase: orNull(r.phase),
    text: orNull(r.text),
    steps: lines(r.steps),
    columns: r.columns.trim() ? cells(r.columns) : [],
    rows: lines(r.rows).map(cells),
    note: orNull(r.note),
    usage: orNull(r.usage),
    use: r.building ? 'building' : 'sheet',
    gameModes: splitKeywords(r.modes),
    source: sourceOf(r),
  }))
  const stratagems: Stratagem[] = d.stratagems.map((s) => ({
    name: s.name.trim(),
    type: orNull(s.type),
    cp: orNull(s.cp),
    detachment: orNull(s.detachment),
    phase: s.phases[0] ?? null,
    phases: s.phases,
    turn: orNull(s.turn),
    limit: orNull(s.limit),
    when: orNull(s.when),
    target: orNull(s.target),
    effect: orNull(s.effect),
    restrictions: orNull(s.restrictions),
    gameModes: splitKeywords(s.modes),
    source: sourceOf(s),
  }))
  const detachments: PackDetachment[] = d.detachments
    .filter((x) => x.name.trim())
    .map((x) => ({
      name: x.name.trim(),
      points: toNumber(x.points),
      tags: splitKeywords(x.tags),
      cantCombineWith: splitKeywords(x.cantCombineWith),
      gameModes: splitKeywords(x.modes),
      note: orNull(x.note),
      source: sourceOf(x),
    }))
  const enhancements: PackEnhancement[] = d.enhancements.map((x) => ({
    name: x.name.trim(),
    points: toNumber(x.points),
    detachment: orNull(x.detachment),
    bearer: orNull(x.bearer),
    bearerKeywords: splitKeywords(x.bearerKeywords),
    effect: orNull(x.effect),
    upgrade: x.upgrade,
    gameModes: splitKeywords(x.modes),
    source: sourceOf(x),
  }))
  return {
    gameSystemKey: system.key,
    name: d.name,
    legend: orNull(d.legend),
    // An empty source clears the pack's; null would keep it.
    source: sourceOf(d) ?? { name: null, url: null, retrieved: null, version: null },
    rules,
    stratagems,
    detachments,
    enhancements,
    checklist: d.checklist
      .filter((c) => c.text.trim())
      .map((c) => ({ phase: c.phase || ANY_PHASE, text: c.text.trim(), detachment: orNull(c.detachment), gameModes: c.gameModes })),
    lookupKeywords: splitKeywords(d.lookup),
  }
}

const setAt = <T,>(items: T[], i: number, value: T) => items.map((x, j) => (j === i ? value : x))
const dropAt = <T,>(items: T[], i: number) => items.filter((_, j) => j !== i)

// Where an item or the pack was copied from.
function SourceFields({ value, onChange }: { value: SourceDraft; onChange: (p: Partial<SourceDraft>) => void }) {
  return (
    <>
      <div className="pack-pair">
        <input
          value={value.sourceName}
          maxLength={120}
          placeholder="Source, e.g. Codex"
          aria-label="Source name"
          onChange={(e) => onChange({ sourceName: e.target.value })}
        />
        <input
          value={value.sourceVersion}
          maxLength={120}
          placeholder="Version or errata"
          aria-label="Source version"
          onChange={(e) => onChange({ sourceVersion: e.target.value })}
        />
      </div>
      <div className="pack-pair">
        <input
          type="url"
          inputMode="url"
          value={value.sourceUrl}
          maxLength={500}
          placeholder="Link (https://...)"
          aria-label="Source link"
          onChange={(e) => onChange({ sourceUrl: e.target.value })}
        />
        <input
          type="date"
          value={value.sourceRetrieved}
          aria-label="Date retrieved"
          onChange={(e) => onChange({ sourceRetrieved: e.target.value })}
        />
      </div>
    </>
  )
}

// Optional fields kept out of the way until wanted.
function More({ open, children }: { open: boolean; children: ReactNode }) {
  return (
    <details className="pack-more" open={open || undefined}>
      <summary>More</summary>
      {children}
    </details>
  )
}

function ModesField({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  return (
    <input
      value={value}
      placeholder="Game modes, comma separated (blank: all)"
      aria-label="Game modes"
      list="pack-modes"
      onChange={(e) => onChange(e.target.value)}
    />
  )
}

// Army rules, stratagems and turn reminders for the reference sheet, typed by the player.
export function RulesPackEditor({ system, pack, detachments, onSaved, onDeleted, onClose }: Props) {
  const [draft, setDraft] = useState<Draft>(() => draftOf(pack))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const patch = (p: Partial<Draft>) => setDraft((d) => ({ ...d, ...p }))
  const setRule = (i: number, p: Partial<RuleDraft>) => patch({ rules: setAt(draft.rules, i, { ...draft.rules[i], ...p }) })
  const setStratagem = (i: number, p: Partial<StratagemDraft>) =>
    patch({ stratagems: setAt(draft.stratagems, i, { ...draft.stratagems[i], ...p }) })
  const setDetachment = (i: number, p: Partial<DetachmentDraft>) =>
    patch({ detachments: setAt(draft.detachments, i, { ...draft.detachments[i], ...p }) })
  const setEnhancement = (i: number, p: Partial<EnhancementDraft>) =>
    patch({ enhancements: setAt(draft.enhancements, i, { ...draft.enhancements[i], ...p }) })
  const togglePhase = (i: number, phase: string) => {
    const has = draft.stratagems[i].phases.some((p) => p.toLowerCase() === phase.toLowerCase())
    setStratagem(i, {
      phases: has ? draft.stratagems[i].phases.filter((p) => p.toLowerCase() !== phase.toLowerCase()) : [...draft.stratagems[i].phases, phase],
    })
  }
  const modesUsed = [
    ...new Set([...draft.rules, ...draft.stratagems, ...draft.detachments, ...draft.enhancements].flatMap((x) => splitKeywords(x.modes))),
  ]
  // Detachments the pack declares, plus the list's, offered for items.
  const detachmentNames = [...new Set([...draft.detachments.map((d) => d.name.trim()).filter(Boolean), ...detachments])]

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])

  async function save(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const fields = fieldsOf(draft, system)
      onSaved(pack ? await updateRulesPack(pack.id, fields) : await createRulesPack(fields))
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the rules pack.')
      setBusy(false)
    }
  }

  async function remove() {
    if (!pack) return
    const others = pack.listCount > 0 ? ` It will be taken out of the ${pack.listCount === 1 ? 'list' : `${pack.listCount} lists`} that use it.` : ''
    if (!confirm(`Delete "${pack.name}"?${others} This cannot be undone.`)) return
    setBusy(true)
    try {
      await deleteRulesPack(pack.id)
      onDeleted(pack.id)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not delete the rules pack.')
      setBusy(false)
    }
  }

  const detachmentList = 'pack-detachments'

  return createPortal(
    <div className="modal-backdrop" onClick={onClose}>
      <form className="modal unit-form pack-form" onClick={(e) => e.stopPropagation()} onSubmit={save}>
        <div className="modal-top">
          <div className="sheet-grip" aria-hidden="true" />
          <button type="button" className="sheet-close" aria-label="Close" onClick={onClose}>
            ×
          </button>
          <div className="modal-head">
            <h3>{pack ? 'Edit rules pack' : 'New rules pack'}</h3>
          </div>
        </div>

        <datalist id={detachmentList}>
          {detachmentNames.map((d) => (
            <option key={d} value={d} />
          ))}
        </datalist>
        <datalist id="pack-modes">
          {modesUsed.map((m) => (
            <option key={m} value={m} />
          ))}
        </datalist>

        <p className="pack-intro">
          Your own notes on the army's rules for the reference sheet. Any list for {system.name} can use this pack.
        </p>

        <div className="uf-fields">
          <label className="uf-wide">
            Name
            <input value={draft.name} maxLength={120} placeholder="e.g. Thousand Sons" onChange={(e) => patch({ name: e.target.value })} />
          </label>
          <label className="uf-wide">
            Legend (optional)
            <input
              value={draft.legend}
              maxLength={400}
              placeholder="Abbreviations, e.g. MW = mortal wounds"
              onChange={(e) => patch({ legend: e.target.value })}
            />
          </label>
        </div>

        <div className="ds-editor">
          <Section title="Rules" count={draft.rules.length}>
            {draft.rules.map((r, i) => (
              <div className="ds-card" key={i}>
                <div className="ds-row">
                  <input
                    className="ds-grow"
                    value={r.name}
                    maxLength={120}
                    placeholder="Rule name"
                    aria-label="Rule name"
                    onChange={(e) => setRule(i, { name: e.target.value })}
                  />
                  <RemoveButton label="Remove rule" onClick={() => patch({ rules: dropAt(draft.rules, i) })} />
                </div>
                <div className="pack-pair">
                  <input
                    value={r.kind}
                    maxLength={40}
                    placeholder="Kind, e.g. Army rule"
                    aria-label="Kind of rule"
                    list="pack-kinds"
                    onChange={(e) => setRule(i, { kind: e.target.value })}
                  />
                  <input
                    value={r.detachment}
                    maxLength={200}
                    placeholder={`${system.detachmentLabel} (blank: all)`}
                    aria-label={`${system.detachmentLabel} it belongs to`}
                    list={detachmentList}
                    onChange={(e) => setRule(i, { detachment: e.target.value })}
                  />
                </div>
                <input
                  value={r.summary}
                  maxLength={300}
                  placeholder="Beside the name: who has it, or when"
                  aria-label="Summary"
                  onChange={(e) => setRule(i, { summary: e.target.value })}
                />
                <PhasePick system={system} value={r.phase} onChange={(phase) => setRule(i, { phase })} />
                <textarea
                  rows={3}
                  value={r.text}
                  maxLength={3000}
                  placeholder="Rule text (optional)"
                  aria-label="Rule text"
                  onChange={(e) => setRule(i, { text: e.target.value })}
                />
                <textarea
                  rows={3}
                  value={r.steps}
                  placeholder="Numbered steps, one per line (optional)"
                  aria-label="Steps"
                  onChange={(e) => setRule(i, { steps: e.target.value })}
                />
                <input
                  value={r.columns}
                  placeholder="Table columns, split with | (optional)"
                  aria-label="Table columns"
                  onChange={(e) => setRule(i, { columns: e.target.value })}
                />
                <textarea
                  rows={3}
                  value={r.rows}
                  placeholder="Table rows, one per line, cells split with |"
                  aria-label="Table rows"
                  onChange={(e) => setRule(i, { rows: e.target.value })}
                />
                <input
                  value={r.note}
                  maxLength={600}
                  placeholder="Note under the rule (optional)"
                  aria-label="Note"
                  onChange={(e) => setRule(i, { note: e.target.value })}
                />
                <More open={!!(r.usage || r.building || r.modes || hasSource(r))}>
                  <input
                    value={r.usage}
                    maxLength={200}
                    placeholder="How often, e.g. Once per battle"
                    aria-label="How often it can be used"
                    onChange={(e) => setRule(i, { usage: e.target.value })}
                  />
                  <label className="pack-check">
                    <input type="checkbox" checked={r.building} onChange={(e) => setRule(i, { building: e.target.checked })} />
                    Army building only: shown in the builder, never printed
                  </label>
                  <ModesField value={r.modes} onChange={(modes) => setRule(i, { modes })} />
                  <SourceFields value={r} onChange={(p) => setRule(i, p)} />
                </More>
              </div>
            ))}
            <div className="ds-add-row">
              <button type="button" className="link-button ds-add" onClick={() => patch({ rules: [...draft.rules, blankRule('Army rule')] })}>
                + Army rule
              </button>
              <button
                type="button"
                className="link-button ds-add"
                onClick={() => patch({ rules: [...draft.rules, blankRule(`${system.detachmentLabel} rule`)] })}
              >
                + {system.detachmentLabel} rule
              </button>
              <button type="button" className="link-button ds-add" onClick={() => patch({ rules: [...draft.rules, blankRule()] })}>
                + Other
              </button>
            </div>
          </Section>

          <Section title="Stratagems" count={draft.stratagems.length}>
            {draft.stratagems.map((s, i) => (
              <div className="ds-card" key={i}>
                <div className="ds-row">
                  <input
                    className="ds-grow"
                    value={s.name}
                    maxLength={120}
                    placeholder="Stratagem name"
                    aria-label="Stratagem name"
                    onChange={(e) => setStratagem(i, { name: e.target.value })}
                  />
                  <input
                    className="ds-pts"
                    value={s.cp}
                    maxLength={8}
                    placeholder="CP"
                    aria-label="CP cost"
                    onChange={(e) => setStratagem(i, { cp: e.target.value })}
                  />
                  <RemoveButton label="Remove stratagem" onClick={() => patch({ stratagems: dropAt(draft.stratagems, i) })} />
                </div>
                <div className="pack-pair">
                  <input
                    value={s.type}
                    maxLength={60}
                    placeholder="Type, e.g. Battle Tactic"
                    aria-label="Stratagem type"
                    onChange={(e) => setStratagem(i, { type: e.target.value })}
                  />
                  <input
                    value={s.detachment}
                    maxLength={200}
                    placeholder={`${system.detachmentLabel} (blank: all)`}
                    aria-label={`${system.detachmentLabel} it belongs to`}
                    list={detachmentList}
                    onChange={(e) => setStratagem(i, { detachment: e.target.value })}
                  />
                </div>
                <div className="pack-phases" role="group" aria-label="Turn checklist phases">
                  <span>Turn checklist</span>
                  {[...system.phases, ANY_PHASE, ...s.phases.filter((p) => ![...system.phases, ANY_PHASE].some((q) => q.toLowerCase() === p.toLowerCase()))].map(
                    (p) => {
                      const on = s.phases.some((x) => x.toLowerCase() === p.toLowerCase())
                      return (
                        <button key={p} type="button" className={`pack-chip-btn${on ? ' active' : ''}`} aria-pressed={on} onClick={() => togglePhase(i, p)}>
                          {phaseLabel(p).replace(/ phase$/, '')}
                        </button>
                      )
                    },
                  )}
                </div>
                <input value={s.when} maxLength={300} placeholder="When" aria-label="When" onChange={(e) => setStratagem(i, { when: e.target.value })} />
                <input
                  value={s.target}
                  maxLength={300}
                  placeholder="Target"
                  aria-label="Target"
                  onChange={(e) => setStratagem(i, { target: e.target.value })}
                />
                <textarea
                  rows={3}
                  value={s.effect}
                  maxLength={1500}
                  placeholder="Effect"
                  aria-label="Effect"
                  onChange={(e) => setStratagem(i, { effect: e.target.value })}
                />
                <More open={!!(s.turn || s.limit || s.restrictions || s.modes || hasSource(s))}>
                  <div className="pack-pair">
                    <select value={s.turn} aria-label="Whose turn" onChange={(e) => setStratagem(i, { turn: e.target.value })}>
                      <option value="">Any turn</option>
                      <option value="yours">Your turn</option>
                      <option value="opponents">Opponent's turn</option>
                      <option value="either">Either turn</option>
                    </select>
                    <select value={s.limit} aria-label="How often" onChange={(e) => setStratagem(i, { limit: e.target.value })}>
                      <option value="">No limit</option>
                      <option value="phase">Once per phase</option>
                      <option value="turn">Once per turn</option>
                      <option value="round">Once per battle round</option>
                      <option value="battle">Once per battle</option>
                    </select>
                  </div>
                  <input
                    value={s.restrictions}
                    maxLength={600}
                    placeholder="Restrictions, e.g. Not on Titanic units"
                    aria-label="Restrictions"
                    onChange={(e) => setStratagem(i, { restrictions: e.target.value })}
                  />
                  <ModesField value={s.modes} onChange={(modes) => setStratagem(i, { modes })} />
                  <SourceFields value={s} onChange={(p) => setStratagem(i, p)} />
                </More>
              </div>
            ))}
            <button type="button" className="link-button ds-add" onClick={() => patch({ stratagems: [...draft.stratagems, blankStratagem()] })}>
              + Stratagem
            </button>
          </Section>

          <Section title={system.enhancementsLabel} count={draft.enhancements.length}>
            <p className="pack-hint">A unit's {system.enhancementLabel.toLowerCase()} with the same name prints this effect, and the list check compares points and keywords.</p>
            {draft.enhancements.map((x, i) => (
              <div className="ds-card" key={i}>
                <div className="ds-row">
                  <input
                    className="ds-grow"
                    value={x.name}
                    maxLength={120}
                    placeholder="Name"
                    aria-label={`${system.enhancementLabel} name`}
                    onChange={(e) => setEnhancement(i, { name: e.target.value })}
                  />
                  <input
                    className="ds-pts"
                    inputMode="numeric"
                    value={x.points}
                    placeholder="Pts"
                    aria-label="Points"
                    onChange={(e) => setEnhancement(i, { points: e.target.value.replace(/[^0-9]/g, '') })}
                  />
                  <RemoveButton label={`Remove ${system.enhancementLabel.toLowerCase()}`} onClick={() => patch({ enhancements: dropAt(draft.enhancements, i) })} />
                </div>
                <div className="pack-pair">
                  <input
                    value={x.detachment}
                    maxLength={200}
                    placeholder={`${system.detachmentLabel} (blank: all)`}
                    aria-label={`${system.detachmentLabel} it belongs to`}
                    list={detachmentList}
                    onChange={(e) => setEnhancement(i, { detachment: e.target.value })}
                  />
                  <input
                    value={x.bearer}
                    maxLength={200}
                    placeholder="Who can take it"
                    aria-label="Who can take it"
                    onChange={(e) => setEnhancement(i, { bearer: e.target.value })}
                  />
                </div>
                <textarea
                  rows={3}
                  value={x.effect}
                  maxLength={1500}
                  placeholder="Effect"
                  aria-label="Effect"
                  onChange={(e) => setEnhancement(i, { effect: e.target.value })}
                />
                <More open={!!(x.bearerKeywords || x.upgrade || x.modes || hasSource(x))}>
                  <input
                    value={x.bearerKeywords}
                    placeholder="Keywords a bearer needs, e.g. Psyker"
                    aria-label="Keywords a bearer needs"
                    onChange={(e) => setEnhancement(i, { bearerKeywords: e.target.value })}
                  />
                  <label className="pack-check">
                    <input type="checkbox" checked={x.upgrade} onChange={(e) => setEnhancement(i, { upgrade: e.target.checked })} />
                    An upgrade bought for a unit
                  </label>
                  <ModesField value={x.modes} onChange={(modes) => setEnhancement(i, { modes })} />
                  <SourceFields value={x} onChange={(p) => setEnhancement(i, p)} />
                </More>
              </div>
            ))}
            <button type="button" className="link-button ds-add" onClick={() => patch({ enhancements: [...draft.enhancements, blankEnhancement()] })}>
              + {system.enhancementLabel}
            </button>
          </Section>

          <Section title={`${system.detachmentLabel}s`} count={draft.detachments.length}>
            <p className="pack-hint">
              Optional. Declaring them lets the list check spot typos, combinations that aren't allowed, and points that differ.
            </p>
            {draft.detachments.map((d, i) => (
              <div className="ds-card" key={i}>
                <div className="ds-row">
                  <input
                    className="ds-grow"
                    value={d.name}
                    maxLength={200}
                    placeholder="Name"
                    aria-label={`${system.detachmentLabel} name`}
                    onChange={(e) => setDetachment(i, { name: e.target.value })}
                  />
                  <input
                    className="ds-pts"
                    inputMode="numeric"
                    value={d.points}
                    placeholder="Pts"
                    aria-label="Points"
                    onChange={(e) => setDetachment(i, { points: e.target.value.replace(/[^0-9]/g, '') })}
                  />
                  <RemoveButton label={`Remove ${system.detachmentLabel.toLowerCase()}`} onClick={() => patch({ detachments: dropAt(draft.detachments, i) })} />
                </div>
                <div className="pack-pair">
                  <input
                    value={d.tags}
                    placeholder="Tags, e.g. Mutant"
                    aria-label="Tags"
                    onChange={(e) => setDetachment(i, { tags: e.target.value })}
                  />
                  <input
                    value={d.cantCombineWith}
                    placeholder="Can't take with (names or tags)"
                    aria-label="Can't be taken with"
                    onChange={(e) => setDetachment(i, { cantCombineWith: e.target.value })}
                  />
                </div>
                <More open={!!(d.note || d.modes || hasSource(d))}>
                  <input
                    value={d.note}
                    maxLength={600}
                    placeholder="Note, e.g. who can take it"
                    aria-label="Note"
                    onChange={(e) => setDetachment(i, { note: e.target.value })}
                  />
                  <ModesField value={d.modes} onChange={(modes) => setDetachment(i, { modes })} />
                  <SourceFields value={d} onChange={(p) => setDetachment(i, p)} />
                </More>
              </div>
            ))}
            <button type="button" className="link-button ds-add" onClick={() => patch({ detachments: [...draft.detachments, blankDetachment()] })}>
              + {system.detachmentLabel}
            </button>
          </Section>

          <Section title="Turn checklist" count={draft.checklist.length}>
            <p className="pack-hint">
              Rules, stratagems and abilities with a phase are listed for you. Add anything else here; text before a colon prints bold.
            </p>
            {draft.checklist.map((c, i) => (
              <div className="ds-row" key={i}>
                <select
                  className="ds-kind pack-phase"
                  value={c.phase}
                  aria-label="Phase"
                  onChange={(e) => patch({ checklist: setAt(draft.checklist, i, { ...c, phase: e.target.value }) })}
                >
                  {[...system.phases, ANY_PHASE].concat(
                    [...system.phases, ANY_PHASE].some((p) => p.toLowerCase() === c.phase.toLowerCase()) ? [] : [c.phase],
                  ).map((p) => (
                    <option key={p} value={p}>
                      {p}
                    </option>
                  ))}
                </select>
                <input
                  className="ds-grow"
                  value={c.text}
                  maxLength={200}
                  placeholder="e.g. Start: attempt Rituals"
                  aria-label="Checklist line"
                  onChange={(e) => patch({ checklist: setAt(draft.checklist, i, { ...c, text: e.target.value }) })}
                />
                <RemoveButton label="Remove line" onClick={() => patch({ checklist: dropAt(draft.checklist, i) })} />
                <input
                  className="pack-line-det"
                  value={c.detachment}
                  maxLength={200}
                  placeholder={`${system.detachmentLabel} (blank: all)`}
                  aria-label={`${system.detachmentLabel} the line is for`}
                  list={detachmentList}
                  onChange={(e) => patch({ checklist: setAt(draft.checklist, i, { ...c, detachment: e.target.value }) })}
                />
              </div>
            ))}
            <button
              type="button"
              className="link-button ds-add"
              onClick={() => patch({ checklist: [...draft.checklist, { phase: system.phases[0] ?? ANY_PHASE, text: '', detachment: '', gameModes: [] }] })}
            >
              + Line
            </button>
          </Section>

          <Section title="Quick lookup" count={splitKeywords(draft.lookup).length}>
            <label className="ds-field">
              Keywords
              <input value={draft.lookup} placeholder="Comma separated, e.g. Psyker, Psychic" onChange={(e) => patch({ lookup: e.target.value })} />
            </label>
            <p className="pack-hint">The sheet lists the units and weapons with each keyword, for picking targets.</p>
          </Section>

          <Section title="Source" count={hasSource(draft) ? 1 : 0}>
            <p className="pack-hint">Where the pack's rules came from. The reference sheet prints it with the date the pack was last saved.</p>
            <SourceFields value={draft} onChange={patch} />
          </Section>
        </div>

        <datalist id="pack-kinds">
          <option value="Army rule" />
          <option value={`${system.detachmentLabel} rule`} />
        </datalist>

        {error && <p className="builder-error">{error}</p>}

        <div className="modal-actions">
          {pack ? (
            <button type="button" className="btn btn-danger" onClick={() => void remove()} disabled={busy}>
              Delete
            </button>
          ) : (
            <button type="button" className="btn" onClick={onClose} disabled={busy}>
              Cancel
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={busy}>
            {busy ? 'Saving…' : 'Save'}
          </button>
        </div>
      </form>
    </div>,
    document.body,
  )
}
