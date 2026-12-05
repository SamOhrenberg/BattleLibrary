import { useEffect, useRef, useState, type FormEvent } from 'react'
import { createPortal } from 'react-dom'
import type { ArmyList, EntryFields, ListEntry } from '../lib/lists'
import type { UnitPreset } from '../lib/presets'
import { useGameSystem } from '../lib/gameSystems'
import { DatasheetEditor } from './DatasheetEditor'
import { enhancementsFromDraft, sheetDraftFrom, sheetFromDraft, type SheetDraft } from './sheetDraft'

// Values the form edits, as typed. Numbers stay strings until submit.
interface Draft {
  name: string
  models: string
  points: string
  wargear: string
  notes: string
  forceId: string
  attachTo: string
  embarkIn: string
  warlord: boolean
}

export interface UnitFormResult {
  fields: EntryFields
  warlord: boolean
  attachTo: string | null
  // The transport picked, or null to disembark; undefined when unchanged.
  embarkIn?: string | null
}

interface Props {
  list: ArmyList
  // The entry being edited; absent when adding.
  entry?: ListEntry
  defaultForceId: string
  presets: UnitPreset[]
  busy?: boolean
  onSubmit: (result: UnitFormResult, addAnother: boolean) => Promise<boolean>
  onSavePreset: (name: string, fields: EntryFields) => void
  onDeletePreset: (id: string) => void
  onDelete?: () => void
  onClose: () => void
}

const toText = (n: number | null | undefined) => (n == null ? '' : String(n))
const digits = (s: string) => s.replace(/[^0-9]/g, '')

function toNumber(s: string): number | null {
  const n = parseInt(s, 10)
  return Number.isNaN(n) ? null : n
}

// The unit an entry rides with: the one it's attached to, else itself.
function groupHead(list: ArmyList, entry: ListEntry | undefined): ListEntry | undefined {
  return (entry?.attachedToEntryId && list.entries.find((e) => e.id === entry.attachedToEntryId)) || entry
}

function draftFrom(entry: ListEntry | undefined, forceId: string, list: ArmyList): Draft {
  return {
    name: entry?.name ?? '',
    models: toText(entry?.modelCount),
    points: toText(entry?.points),
    wargear: entry?.wargear ?? '',
    notes: entry?.notes ?? '',
    forceId: entry?.forceId ?? forceId,
    attachTo: entry?.attachedToEntryId ?? '',
    embarkIn: groupHead(list, entry)?.embarkedInEntryId ?? '',
    warlord: entry?.isWarlord ?? false,
  }
}

// A bottom sheet for adding or editing one unit. Every field is optional.
export function UnitForm({
  list,
  entry,
  defaultForceId,
  presets,
  busy,
  onSubmit,
  onSavePreset,
  onDeletePreset,
  onDelete,
  onClose,
}: Props) {
  const system = useGameSystem(list.gameSystemKey)
  const [draft, setDraft] = useState<Draft>(() => draftFrom(entry, defaultForceId, list))
  const [sheet, setSheet] = useState<SheetDraft>(() => sheetDraftFrom(entry?.datasheet, entry?.enhancements ?? [], system))
  // Bumped when the sheet is replaced wholesale, so its sections reopen to match.
  const [sheetKey, setSheetKey] = useState(0)
  const [presetName, setPresetName] = useState<string | null>(null)
  const nameRef = useRef<HTMLInputElement>(null)
  const editing = entry !== undefined

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => setDraft((d) => ({ ...d, [key]: value }))

  function fields(): EntryFields {
    return {
      name: draft.name,
      points: toNumber(draft.points),
      modelCount: toNumber(draft.models),
      wargear: draft.wargear,
      enhancements: enhancementsFromDraft(sheet),
      notes: draft.notes,
      forceId: draft.forceId || null,
      datasheet: sheetFromDraft(sheet),
    }
  }

  function applyPreset(p: UnitPreset) {
    setDraft((d) => ({
      ...d,
      name: p.unitName,
      models: toText(p.modelCount),
      points: toText(p.points),
      wargear: p.wargear ?? '',
      notes: p.notes ?? '',
    }))
    setSheet(sheetDraftFrom(p.datasheet, p.enhancements, system))
    setSheetKey((k) => k + 1)
  }

  async function submit(addAnother: boolean) {
    const embarkIn = draft.embarkIn !== (head?.embarkedInEntryId ?? '') ? draft.embarkIn || null : undefined
    const ok = await onSubmit({ fields: fields(), warlord: draft.warlord, attachTo: draft.attachTo || null, embarkIn }, addAnother)
    if (ok && addAnother) {
      setDraft(draftFrom(undefined, draft.forceId, list))
      setSheet(sheetDraftFrom(null, [], system))
      setSheetKey((k) => k + 1)
      nameRef.current?.focus()
    }
  }

  function onFormSubmit(e: FormEvent) {
    e.preventDefault()
    void submit(false)
  }

  // Attach targets: other top-level units. Attachments are one level deep, so a
  // unit that already has units attached to it can't attach elsewhere.
  const hasAttached = entry !== undefined && list.entries.some((x) => x.attachedToEntryId === entry.id)
  const attachable = hasAttached
    ? []
    : list.entries.filter((e) => e.id !== entry?.id && e.attachedToEntryId === null)

  // Transports: other standalone units that aren't riding in anything. A unit
  // rides with the unit it's attached to, and one carrying others can't embark.
  const head = groupHead(list, entry)
  const carries = head !== undefined && list.entries.some((x) => x.embarkedInEntryId === head.id)
  const transports = carries
    ? []
    : list.entries.filter(
        (e) => e.id !== head?.id && e.id !== entry?.id && e.attachedToEntryId === null && e.embarkedInEntryId === null,
      )

  // Portaled to body: a themed .card (backdrop-filter, clip-path) would otherwise
  // anchor or clip this fixed sheet.
  return createPortal(
    <div className="modal-backdrop" onClick={onClose}>
      <form className="modal unit-form" onClick={(e) => e.stopPropagation()} onSubmit={onFormSubmit}>
        <div className="modal-top">
          <div className="sheet-grip" aria-hidden="true" />
          <button type="button" className="sheet-close" aria-label="Close" onClick={onClose}>
            ×
          </button>
          <div className="modal-head">
            <h3>
              {editing ? 'Edit' : 'Add'} {system.unitLabel.toLowerCase()}
            </h3>
          </div>
        </div>

        {!editing && presets.length > 0 && (
          <div className="uf-presets">
            <span className="uf-label">From a preset</span>
            <div className="uf-chips">
              {presets.map((p) => (
                <span className="uf-chip" key={p.id}>
                  <button type="button" onClick={() => applyPreset(p)}>
                    {p.name}
                  </button>
                  <button
                    type="button"
                    className="uf-chip-x"
                    aria-label={`Delete preset ${p.name}`}
                    onClick={() => {
                      if (confirm(`Delete the preset "${p.name}"?`)) onDeletePreset(p.id)
                    }}
                  >
                    ×
                  </button>
                </span>
              ))}
            </div>
          </div>
        )}

        <div className="uf-fields">
          <label className="uf-wide">
            Unit
            <input
              ref={nameRef}
              value={draft.name}
              maxLength={200}
              placeholder="e.g. Intercessor Squad"
              autoFocus={!editing}
              onChange={(e) => set('name', e.target.value)}
              data-tour="unit-name"
            />
          </label>
          <label>
            Models
            <input inputMode="numeric" value={draft.models} placeholder="-" onChange={(e) => set('models', digits(e.target.value))} />
          </label>
          <label>
            Points
            <input inputMode="numeric" value={draft.points} placeholder="-" onChange={(e) => set('points', digits(e.target.value))} />
          </label>
          <label className="uf-wide">
            Wargear
            <textarea
              rows={3}
              value={draft.wargear}
              maxLength={2000}
              placeholder="One item per line"
              onChange={(e) => set('wargear', e.target.value)}
            />
          </label>
          <label className="uf-wide">
            Notes
            <textarea rows={2} value={draft.notes} maxLength={2000} onChange={(e) => set('notes', e.target.value)} />
          </label>
          {list.forces.length > 1 && (
            <label>
              Section
              <select value={draft.forceId} onChange={(e) => set('forceId', e.target.value)}>
                {list.forces.map((f) => (
                  <option key={f.id} value={f.id}>
                    {f.name}
                  </option>
                ))}
              </select>
            </label>
          )}
          {attachable.length > 0 && (
            <label>
              Attached to
              <select value={draft.attachTo} onChange={(e) => set('attachTo', e.target.value)}>
                <option value="">Nothing</option>
                {attachable.map((e) => (
                  <option key={e.id} value={e.id}>
                    {e.name}
                  </option>
                ))}
              </select>
            </label>
          )}
          {transports.length > 0 && (
            <label>
              Embarked in
              <select value={draft.embarkIn} onChange={(e) => set('embarkIn', e.target.value)}>
                <option value="">Nothing</option>
                {transports.map((e) => (
                  <option key={e.id} value={e.id}>
                    {e.name}
                  </option>
                ))}
              </select>
              {head && head !== entry && <span className="uf-note">Rides with {head.name}</span>}
            </label>
          )}
          <label className="uf-check uf-wide">
            <input type="checkbox" checked={draft.warlord} onChange={(e) => set('warlord', e.target.checked)} />
            Warlord
          </label>
        </div>

        <DatasheetEditor key={sheetKey} system={system} draft={sheet} onChange={setSheet} />

        <div className="uf-preset-save">
          {presetName === null ? (
            <button type="button" className="link-button" onClick={() => setPresetName(draft.name)}>
              Save as preset
            </button>
          ) : (
            <span className="uf-preset-row">
              <input
                value={presetName}
                maxLength={80}
                placeholder="Preset name"
                aria-label="Preset name"
                autoFocus
                onChange={(e) => setPresetName(e.target.value)}
              />
              <button
                type="button"
                className="btn btn-sm"
                onClick={() => {
                  onSavePreset(presetName, fields())
                  setPresetName(null)
                }}
              >
                Save preset
              </button>
              <button type="button" className="btn btn-sm ghost" onClick={() => setPresetName(null)}>
                Cancel
              </button>
            </span>
          )}
        </div>

        <div className="modal-actions">
          {editing && onDelete ? (
            <button type="button" className="btn btn-danger" onClick={onDelete} disabled={busy}>
              Remove
            </button>
          ) : (
            <button type="button" className="btn" onClick={() => void submit(true)} disabled={busy}>
              Add another
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={busy} data-tour="unit-save">
            {editing ? 'Save' : 'Add'}
          </button>
        </div>
      </form>
    </div>,
    document.body,
  )
}
