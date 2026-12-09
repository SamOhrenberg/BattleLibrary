import { useState, type ReactNode } from 'react'
import { splitKeywords, type DatasheetStat } from '../lib/datasheet'
import { weaponColumns, type GameSystem } from '../lib/gameSystems'
import { phaseLabel, phaseOptions } from '../lib/rulesPacks'
import { blankStats, type SheetDraft, type WeaponDraft } from './sheetDraft'
import './datasheet.css'

const digits = (s: string) => s.replace(/[^0-9]/g, '')

interface Props {
  system: GameSystem
  draft: SheetDraft
  onChange: (next: SheetDraft) => void
}

// Collapsible sections for enhancements, stat lines, weapons, abilities and keywords.
export function DatasheetEditor({ system, draft, onChange }: Props) {
  const patch = (p: Partial<SheetDraft>) => onChange({ ...draft, ...p })
  const setAt = <T,>(items: T[], i: number, value: T) => items.map((x, j) => (j === i ? value : x))
  const dropAt = <T,>(items: T[], i: number) => items.filter((_, j) => j !== i)

  const filled = (stats: DatasheetStat[]) => stats.some((s) => s.value.trim())
  const statCount = draft.statLines.filter((l) => filled(l.stats)).length
  const multiLine = draft.statLines.length > 1
  const kwCount = splitKeywords(draft.keywords).length + splitKeywords(draft.factionKeywords).length

  return (
    <div className="ds-editor">
      <Section title={system.enhancementsLabel} count={draft.enhancements.length}>
        {draft.enhancements.map((e, i) => (
          <div className="ds-card" key={i}>
            <div className="ds-row">
              <input
                className="ds-grow"
                value={e.name}
                maxLength={200}
                placeholder={system.enhancementLabel}
                aria-label={`${system.enhancementLabel} name`}
                onChange={(ev) => patch({ enhancements: setAt(draft.enhancements, i, { ...e, name: ev.target.value }) })}
              />
              <input
                className="ds-pts"
                inputMode="numeric"
                value={e.points}
                placeholder="Pts"
                aria-label={`${system.enhancementLabel} points`}
                onChange={(ev) => patch({ enhancements: setAt(draft.enhancements, i, { ...e, points: digits(ev.target.value) }) })}
              />
              <RemoveButton label={`Remove ${system.enhancementLabel.toLowerCase()}`} onClick={() => patch({ enhancements: dropAt(draft.enhancements, i) })} />
            </div>
            <textarea
              rows={2}
              value={e.text}
              maxLength={3000}
              placeholder="What it does (optional)"
              aria-label={`${system.enhancementLabel} text`}
              onChange={(ev) => patch({ enhancements: setAt(draft.enhancements, i, { ...e, text: ev.target.value }) })}
            />
          </div>
        ))}
        <button
          type="button"
          className="link-button ds-add"
          onClick={() => patch({ enhancements: [...draft.enhancements, { name: '', points: '', text: '' }] })}
        >
          + {system.enhancementLabel}
        </button>
      </Section>

      <Section title="Stat lines" count={statCount}>
        {draft.statLines.map((l, i) => (
          <div className="ds-card" key={i}>
            <div className="ds-row">
              <input
                className="ds-grow"
                value={l.name}
                maxLength={120}
                placeholder={multiLine ? 'Model, e.g. Aspiring Sorcerer' : 'Name (optional)'}
                aria-label="Stat line name"
                onChange={(ev) => patch({ statLines: setAt(draft.statLines, i, { ...l, name: ev.target.value }) })}
              />
              <RemoveButton label="Remove stat line" onClick={() => patch({ statLines: dropAt(draft.statLines, i) })} />
            </div>
            <StatGrid stats={l.stats} fixed={system.unitStats} onChange={(stats) => patch({ statLines: setAt(draft.statLines, i, { ...l, stats }) })} />
            <button
              type="button"
              className="link-button ds-add"
              onClick={() => patch({ statLines: setAt(draft.statLines, i, { ...l, stats: [...l.stats, { label: '', value: '' }] }) })}
            >
              + Stat
            </button>
          </div>
        ))}
        <button
          type="button"
          className="link-button ds-add"
          // A new line takes the first line's columns, custom ones included.
          onClick={() => {
            const labels = draft.statLines[0]?.stats.map((s) => s.label) ?? system.unitStats
            patch({ statLines: [...draft.statLines, { name: '', stats: blankStats(labels) }] })
          }}
        >
          + Stat line
        </button>
      </Section>

      <Section title="Weapons" count={draft.weapons.length}>
        {draft.weapons.map((w, i) => (
          <div className="ds-card" key={i}>
            <div className="ds-row">
              <input
                className="ds-grow"
                value={w.name}
                maxLength={120}
                placeholder={w.type ? `${w.type} weapon` : 'Weapon'}
                aria-label="Weapon name"
                onChange={(ev) => patch({ weapons: setAt(draft.weapons, i, { ...w, name: ev.target.value }) })}
              />
              {typeNames(system, w.type).length > 1 && (
                <select
                  className="ds-kind"
                  value={w.type}
                  aria-label="Weapon type"
                  onChange={(ev) => patch({ weapons: setAt(draft.weapons, i, changeType(w, ev.target.value, system)) })}
                >
                  {typeNames(system, w.type).map((t) => (
                    <option key={t} value={t}>
                      {t || 'No type'}
                    </option>
                  ))}
                </select>
              )}
              <RemoveButton label="Remove weapon" onClick={() => patch({ weapons: dropAt(draft.weapons, i) })} />
            </div>
            <StatGrid stats={w.stats} fixed={w.type ? weaponColumns(system, w.type) : []} onChange={(stats) => patch({ weapons: setAt(draft.weapons, i, { ...w, stats }) })} />
            <input
              value={w.keywords}
              placeholder="Abilities, comma separated"
              aria-label="Weapon abilities"
              onChange={(ev) => patch({ weapons: setAt(draft.weapons, i, { ...w, keywords: ev.target.value }) })}
            />
            <input
              value={w.carriedBy}
              maxLength={60}
              placeholder="Carried by (optional), e.g. 9 Rubric Marines"
              aria-label="Models that carry this weapon"
              onChange={(ev) => patch({ weapons: setAt(draft.weapons, i, { ...w, carriedBy: ev.target.value }) })}
            />
          </div>
        ))}
        <div className="ds-add-row">
          {(system.weaponTypes.length > 0 ? system.weaponTypes.map((t) => t.name) : ['']).map((t) => (
            <button
              key={t}
              type="button"
              className="link-button ds-add"
              onClick={() => patch({ weapons: [...draft.weapons, newWeapon(system, t)] })}
            >
              + {t || 'Weapon'}
            </button>
          ))}
        </div>
      </Section>

      <Section title="Abilities" count={draft.abilities.length}>
        {draft.abilities.map((a, i) => (
          <div className="ds-card" key={i}>
            <div className="ds-row">
              <input
                className="ds-grow"
                value={a.name}
                maxLength={120}
                placeholder="Ability name"
                aria-label="Ability name"
                onChange={(ev) => patch({ abilities: setAt(draft.abilities, i, { ...a, name: ev.target.value }) })}
              />
              <RemoveButton label="Remove ability" onClick={() => patch({ abilities: dropAt(draft.abilities, i) })} />
            </div>
            {a.fromPack ? (
              <p className="pack-hint">Prints the text of the rules pack rule with this name, so it's kept in one place.</p>
            ) : (
              <textarea
                rows={3}
                value={a.text}
                maxLength={3000}
                placeholder="What it does"
                aria-label="Ability text"
                onChange={(ev) => patch({ abilities: setAt(draft.abilities, i, { ...a, text: ev.target.value }) })}
              />
            )}
            <label className="pack-check">
              <input
                type="checkbox"
                checked={!!a.fromPack}
                onChange={(ev) => patch({ abilities: setAt(draft.abilities, i, { ...a, fromPack: ev.target.checked }) })}
              />
              Text from rules pack
            </label>
            <PhasePick
              system={system}
              value={a.phase}
              onChange={(phase) => patch({ abilities: setAt(draft.abilities, i, { ...a, phase }) })}
            />
          </div>
        ))}
        <button type="button" className="link-button ds-add" onClick={() => patch({ abilities: [...draft.abilities, { name: '', text: '', phase: '' }] })}>
          + Ability
        </button>
      </Section>

      <Section title="Keywords" count={kwCount}>
        <label className="ds-field">
          Keywords
          <textarea
            rows={2}
            value={draft.keywords}
            placeholder="Comma separated, e.g. Monster, Character, Fly"
            onChange={(ev) => patch({ keywords: ev.target.value })}
          />
        </label>
        <label className="ds-field">
          Faction keywords
          <input value={draft.factionKeywords} placeholder="Comma separated" onChange={(ev) => patch({ factionKeywords: ev.target.value })} />
        </label>
      </Section>
    </div>
  )
}

function newWeapon(system: GameSystem, type: string): WeaponDraft {
  return { name: '', type, stats: blankStats(type ? weaponColumns(system, type) : []), keywords: '', carriedBy: '' }
}

// The system's weapon types, plus a saved type it no longer defines.
function typeNames(system: GameSystem, current: string): string[] {
  const names = system.weaponTypes.map((t) => t.name)
  return names.some((n) => n.toLowerCase() === current.toLowerCase()) ? names : [current, ...names]
}

// Renames default columns position by position, keeping typed values.
function changeType(w: WeaponDraft, type: string, system: GameSystem): WeaponDraft {
  const from = weaponColumns(system, w.type)
  const to = weaponColumns(system, type)
  const stats = w.stats.map((s) => {
    const i = from.indexOf(s.label)
    return i >= 0 && to[i] ? { ...s, label: to[i] } : s
  })
  const have = new Set(stats.map((s) => s.label.toLowerCase()))
  const added = to.filter((l) => !have.has(l.toLowerCase())).map((label) => ({ label, value: '' }))
  return { ...w, type, stats: [...stats, ...added] }
}

// One small cell per stat; only stats the system doesn't define get an editable name.
function StatGrid({ stats, fixed, onChange }: { stats: DatasheetStat[]; fixed: string[]; onChange: (next: DatasheetStat[]) => void }) {
  // Labels typed in this session stay editable even once they match a column.
  const [typed, setTyped] = useState<ReadonlySet<number>>(new Set())
  const isFixed = (s: DatasheetStat, i: number) => !typed.has(i) && fixed.some((f) => f.toLowerCase() === s.label.trim().toLowerCase())
  return (
    <div className="ds-stats">
      {stats.map((s, i) => (
        <div className="ds-stat" key={i}>
          {isFixed(s, i) ? (
            <span className="ds-stat-label ds-stat-fixed">{s.label}</span>
          ) : (
            <input
              className="ds-stat-label"
              value={s.label}
              maxLength={12}
              placeholder="Stat"
              aria-label="Stat name"
              onChange={(ev) => {
                setTyped((t) => new Set(t).add(i))
                onChange(stats.map((x, j) => (j === i ? { ...x, label: ev.target.value } : x)))
              }}
            />
          )}
          <input
            className="ds-stat-value"
            value={s.value}
            maxLength={24}
            placeholder="-"
            aria-label={`${s.label || 'Stat'} value`}
            onChange={(ev) => onChange(stats.map((x, j) => (j === i ? { ...x, value: ev.target.value } : x)))}
          />
        </div>
      ))}
    </div>
  )
}

// Puts an item on the reference sheet's turn checklist under a phase.
export function PhasePick({ system, value, onChange }: { system: GameSystem; value: string; onChange: (phase: string) => void }) {
  return (
    <label className="ds-phase">
      Turn checklist
      <select value={value} onChange={(ev) => onChange(ev.target.value)}>
        <option value="">Not listed</option>
        {phaseOptions(system, value).map((p) => (
          <option key={p} value={p}>
            {phaseLabel(p)}
          </option>
        ))}
      </select>
    </label>
  )
}

// Starts open when it already holds something; after that the player decides.
export function Section({ title, count, children }: { title: string; count: number; children: ReactNode }) {
  const [open, setOpen] = useState(count > 0)
  return (
    <details className="ds-sec" open={open} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>
        {title}
        {count > 0 && <span className="ds-count">{count}</span>}
      </summary>
      {children}
    </details>
  )
}

export function RemoveButton({ label, onClick }: { label: string; onClick: () => void }) {
  return (
    <button type="button" className="icon-btn ds-x" aria-label={label} onClick={onClick}>
      ×
    </button>
  )
}
