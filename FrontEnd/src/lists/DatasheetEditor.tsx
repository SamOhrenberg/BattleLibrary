import { useState, type ReactNode } from 'react'
import { splitKeywords, type DatasheetStat } from '../lib/datasheet'
import { weaponColumns, type GameSystem } from '../lib/gameSystems'
import { blankStats, type SheetDraft, type WeaponDraft } from './sheetDraft'
import './datasheet.css'

const digits = (s: string) => s.replace(/[^0-9]/g, '')

interface Props {
  system: GameSystem
  draft: SheetDraft
  onChange: (next: SheetDraft) => void
}

// Collapsible sections for enhancements, stat line, weapons, abilities and keywords.
export function DatasheetEditor({ system, draft, onChange }: Props) {
  const patch = (p: Partial<SheetDraft>) => onChange({ ...draft, ...p })
  const setAt = <T,>(items: T[], i: number, value: T) => items.map((x, j) => (j === i ? value : x))
  const dropAt = <T,>(items: T[], i: number) => items.filter((_, j) => j !== i)

  const filled = (stats: DatasheetStat[]) => stats.some((s) => s.value.trim())
  const statCount = (filled(draft.stats) ? 1 : 0) + draft.statLines.filter((l) => filled(l.stats)).length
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
        <StatGrid stats={draft.stats} onChange={(stats) => patch({ stats })} />
        {draft.statLines.map((l, i) => (
          <div className="ds-card" key={i}>
            <div className="ds-row">
              <input
                className="ds-grow"
                value={l.name}
                maxLength={120}
                placeholder="Model, e.g. Aspiring Sorcerer"
                aria-label="Stat line name"
                onChange={(ev) => patch({ statLines: setAt(draft.statLines, i, { ...l, name: ev.target.value }) })}
              />
              <RemoveButton label="Remove stat line" onClick={() => patch({ statLines: dropAt(draft.statLines, i) })} />
            </div>
            <StatGrid stats={l.stats} onChange={(stats) => patch({ statLines: setAt(draft.statLines, i, { ...l, stats }) })} />
            <button
              type="button"
              className="link-button ds-add"
              onClick={() => patch({ statLines: setAt(draft.statLines, i, { ...l, stats: [...l.stats, { label: '', value: '' }] }) })}
            >
              + Stat
            </button>
          </div>
        ))}
        <div className="ds-add-row">
          <button
            type="button"
            className="link-button ds-add"
            onClick={() => patch({ stats: [...draft.stats, { label: '', value: '' }] })}
          >
            + Stat
          </button>
          <button
            type="button"
            className="link-button ds-add"
            // A new line takes the unit's own columns, custom ones included.
            onClick={() => patch({ statLines: [...draft.statLines, { name: '', stats: blankStats(draft.stats.map((s) => s.label)) }] })}
          >
            + Named stat line
          </button>
        </div>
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
            <StatGrid stats={w.stats} onChange={(stats) => patch({ weapons: setAt(draft.weapons, i, { ...w, stats }) })} />
            <input
              value={w.keywords}
              placeholder="Abilities, comma separated"
              aria-label="Weapon abilities"
              onChange={(ev) => patch({ weapons: setAt(draft.weapons, i, { ...w, keywords: ev.target.value }) })}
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
            <textarea
              rows={3}
              value={a.text}
              maxLength={3000}
              placeholder="What it does"
              aria-label="Ability text"
              onChange={(ev) => patch({ abilities: setAt(draft.abilities, i, { ...a, text: ev.target.value }) })}
            />
          </div>
        ))}
        <button type="button" className="link-button ds-add" onClick={() => patch({ abilities: [...draft.abilities, { name: '', text: '' }] })}>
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
  return { name: '', type, stats: blankStats(type ? weaponColumns(system, type) : []), keywords: '' }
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

// One small cell per stat: an editable label above its value.
function StatGrid({ stats, onChange }: { stats: DatasheetStat[]; onChange: (next: DatasheetStat[]) => void }) {
  return (
    <div className="ds-stats">
      {stats.map((s, i) => (
        <div className="ds-stat" key={i}>
          <input
            className="ds-stat-label"
            value={s.label}
            maxLength={12}
            placeholder="Stat"
            aria-label="Stat name"
            onChange={(ev) => onChange(stats.map((x, j) => (j === i ? { ...x, label: ev.target.value } : x)))}
          />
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

// Starts open when it already holds something; after that the player decides.
function Section({ title, count, children }: { title: string; count: number; children: ReactNode }) {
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

function RemoveButton({ label, onClick }: { label: string; onClick: () => void }) {
  return (
    <button type="button" className="icon-btn ds-x" aria-label={label} onClick={onClick}>
      ×
    </button>
  )
}
