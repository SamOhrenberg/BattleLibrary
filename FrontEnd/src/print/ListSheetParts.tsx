import type { CSSProperties, ReactNode } from 'react'
import type { ListEntry } from '../lib/lists'
import { abilityNames, hasKeyword, plural, splitLead, wargearLines, type PrintRow } from './units'

export function Def({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div>
      <dt>{term}</dt>
      <dd>{children}</dd>
    </div>
  )
}

export function UnitRow({ row, grid, usesPoints, showAbilities }: { row: PrintRow; grid: CSSProperties; usesPoints: boolean; showAbilities: boolean }) {
  const e: ListEntry = row.entry
  const sub = [
    e.modelCount != null ? plural(e.modelCount, 'model', 'models') : null,
    row.leads ? `leads ${row.leads}` : null,
    row.embarkedIn ? `in ${row.embarkedIn}` : null,
    hasKeyword(e, 'battleline') ? 'Battleline' : null,
  ].filter(Boolean)
  return (
    <div className={`ls-row${row.bodyguard ? ' ls-bodyguard' : ''}`} style={grid}>
      <div className="ls-unit">
        <span className="ls-name">{e.name}</span>
        {sub.length > 0 && <span className="ls-sub">{sub.join(' · ')}</span>}
        {e.enhancements.map((x, i) => (
          <span className="ls-enh" key={i}>
            {x.name}
            {x.points != null && ` (${x.points})`}
          </span>
        ))}
        {e.isWarlord && <span className="ps-tag solid">Warlord</span>}
      </div>
      {usesPoints && <span className="ls-num ls-pts">{e.cost}</span>}
      <div className="ls-gear">
        {wargearLines(e).map((line, i) => {
          const [lead, rest] = splitLead(line)
          return (
            <span className="ls-line" key={i}>
              {lead && <b>{lead}: </b>}
              {rest}
            </span>
          )
        })}
        {e.notes && <span className="ls-note">{e.notes}</span>}
      </div>
      {showAbilities && <div className="ls-abil">{abilityNames(e).join(' · ')}</div>}
    </div>
  )
}
