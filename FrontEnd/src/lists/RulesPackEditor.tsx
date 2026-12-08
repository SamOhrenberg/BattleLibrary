import { useEffect, useState, type FormEvent } from 'react'
import { createPortal } from 'react-dom'
import { ApiError } from '../lib/api'
import { splitKeywords } from '../lib/datasheet'
import type { GameSystem } from '../lib/gameSystems'
import {
  ANY_PHASE,
  createRulesPack,
  deleteRulesPack,
  updateRulesPack,
  type PackRule,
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

interface RuleDraft {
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
}

type StratagemDraft = { [K in keyof Stratagem]: string }

interface Draft {
  name: string
  legend: string
  rules: RuleDraft[]
  stratagems: StratagemDraft[]
  checklist: { phase: string; text: string }[]
  lookup: string
}

const cells = (line: string) => line.split('|').map((c) => c.trim())
const lines = (text: string) => text.split('\n').map((l) => l.trim()).filter(Boolean)
const orNull = (s: string) => s.trim() || null

const blankRule = (kind = ''): RuleDraft => ({
  name: '', kind, detachment: '', summary: '', phase: '', text: '', steps: '', columns: '', rows: '', note: '',
})
const blankStratagem = (): StratagemDraft => ({
  name: '', type: '', cp: '', detachment: '', phase: '', when: '', target: '', effect: '',
})

function draftOf(pack: RulesPack | undefined): Draft {
  return {
    name: pack?.name ?? '',
    legend: pack?.legend ?? '',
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
    })),
    stratagems: (pack?.stratagems ?? []).map((s) => ({
      name: s.name,
      type: s.type ?? '',
      cp: s.cp ?? '',
      detachment: s.detachment ?? '',
      phase: s.phase ?? '',
      when: s.when ?? '',
      target: s.target ?? '',
      effect: s.effect ?? '',
    })),
    checklist: pack?.checklist.map((c) => ({ ...c })) ?? [],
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
  }))
  const stratagems: Stratagem[] = d.stratagems.map((s) => ({
    name: s.name.trim(),
    type: orNull(s.type),
    cp: orNull(s.cp),
    detachment: orNull(s.detachment),
    phase: orNull(s.phase),
    when: orNull(s.when),
    target: orNull(s.target),
    effect: orNull(s.effect),
  }))
  return {
    gameSystemKey: system.key,
    name: d.name,
    legend: orNull(d.legend),
    rules,
    stratagems,
    checklist: d.checklist.filter((c) => c.text.trim()).map((c) => ({ phase: c.phase || ANY_PHASE, text: c.text.trim() })),
    lookupKeywords: splitKeywords(d.lookup),
  }
}

const setAt = <T,>(items: T[], i: number, value: T) => items.map((x, j) => (j === i ? value : x))
const dropAt = <T,>(items: T[], i: number) => items.filter((_, j) => j !== i)

// Army rules, stratagems and turn reminders for the reference sheet, typed by the player.
export function RulesPackEditor({ system, pack, detachments, onSaved, onDeleted, onClose }: Props) {
  const [draft, setDraft] = useState<Draft>(() => draftOf(pack))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const patch = (p: Partial<Draft>) => setDraft((d) => ({ ...d, ...p }))
  const setRule = (i: number, p: Partial<RuleDraft>) => patch({ rules: setAt(draft.rules, i, { ...draft.rules[i], ...p }) })
  const setStratagem = (i: number, p: Partial<StratagemDraft>) =>
    patch({ stratagems: setAt(draft.stratagems, i, { ...draft.stratagems[i], ...p }) })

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
    const others = pack.listCount > 1 ? ` ${pack.listCount} lists use it and will have no rules pack.` : ''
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
          {detachments.map((d) => (
            <option key={d} value={d} />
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
                <PhasePick system={system} value={s.phase} onChange={(phase) => setStratagem(i, { phase })} />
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
              </div>
            ))}
            <button type="button" className="link-button ds-add" onClick={() => patch({ stratagems: [...draft.stratagems, blankStratagem()] })}>
              + Stratagem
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
              </div>
            ))}
            <button
              type="button"
              className="link-button ds-add"
              onClick={() => patch({ checklist: [...draft.checklist, { phase: system.phases[0] ?? ANY_PHASE, text: '' }] })}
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
