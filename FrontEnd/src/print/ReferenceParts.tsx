import type { ReactNode } from 'react'
import { limitLabel, phaseLabel, turnLabel, type PackRule, type Stratagem } from '../lib/rulesPacks'
import type { CheckPhase, LookupRow } from './reference'
import { splitLead } from './units'

// Text before a colon prints bold.
export function Lead({ line }: { line: string }) {
  const [lead, rest] = splitLead(line)
  return lead ? (
    <>
      <b>{lead}:</b> {rest}
    </>
  ) : (
    <>{line}</>
  )
}

// A titled box. "open" leaves the bottom edge for the blocks that follow it.
export function RefSection({ title, aside, open, children }: { title: string; aside?: string | null; open?: boolean; children?: ReactNode }) {
  return (
    <section className={`pr-sec${open ? ' pr-open' : ''}`}>
      <h2>
        {title}
        {aside && <span>{aside}</span>}
      </h2>
      {children && <div className="pr-body">{children}</div>}
    </section>
  )
}

export function Checklist({ phases }: { phases: CheckPhase[] }) {
  const cols = phases.length <= 4 ? phases.length : 3
  const fillers = (cols - (phases.length % cols)) % cols
  return (
    <RefSection title="Turn checklist" aside="what this army can do, by phase">
      <div className="pr-phases" style={{ gridTemplateColumns: `repeat(${cols}, minmax(0, 1fr))` }}>
        {phases.map((p) => (
          <div key={p.phase}>
            <h3>{phaseLabel(p.phase)}</h3>
            <ul>
              {p.items.map((item, i) => (
                <li key={i}>
                  {item.bold && <b>{item.bold}</b>}
                  {item.bold && item.rest ? ' ' : ''}
                  {item.rest}
                </li>
              ))}
            </ul>
          </div>
        ))}
        {Array.from({ length: fillers }, (_, i) => (
          <div key={`f${i}`} aria-hidden="true" />
        ))}
      </div>
    </RefSection>
  )
}

const isShort = (cell: string) => cell.length > 0 && cell.length <= 3

export function RuleBlock({ rule }: { rule: PackRule }) {
  const width = Math.max(rule.columns.length, ...rule.rows.map((r) => r.length), 0)
  const pad = (cells: string[]) => [...cells, ...Array<string>(width - cells.length).fill('')]
  const tight = rule.rows.every((r) => (r[0] ?? '').length <= 30)
  const title = [rule.kind, rule.name].filter(Boolean).join(': ')
  return (
    <RefSection title={title || 'Rule'} aside={[rule.summary, rule.usage].filter(Boolean).join(' · ') || null}>
      {rule.text && <p className="pr-text">{rule.text}</p>}
      {rule.steps.length > 0 && (
        <ol className="pr-steps">
          {rule.steps.map((s, i) => (
            <li key={i}>
              <Lead line={s} />
            </li>
          ))}
        </ol>
      )}
      {width > 0 && rule.rows.length > 0 && (
        <table className={`pr-table${tight ? ' pr-tight' : ''}`}>
          {rule.columns.length > 0 && (
            <thead>
              <tr>
                {pad(rule.columns).map((c, i) => (
                  <th key={i}>{c}</th>
                ))}
              </tr>
            </thead>
          )}
          <tbody>
            {rule.rows.map((row, r) => (
              <tr key={r}>
                {pad(row).map((c, i) => (
                  <td key={i} className={i === 0 ? 'pr-nm' : isShort(c) ? 'pr-c' : undefined}>
                    {i === 0 ? c : <Lead line={c} />}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {rule.note && (
        <div className="pr-note">
          <Lead line={rule.note} />
        </div>
      )}
    </RefSection>
  )
}

export interface PrintEnhancement {
  name: string
  points: number | null
  unit: string
  text: string | null
}

export function Enhancements({ title, aside, items }: { title: string; aside: string; items: PrintEnhancement[] }) {
  return (
    <RefSection title={title} aside={aside}>
      <table className="pr-table pr-enh">
        <colgroup>
          <col style={{ width: '30%' }} />
          <col />
        </colgroup>
        <tbody>
          {items.map((x, i) => (
            <tr key={i}>
              <td className="pr-nm">
                {x.name}
                {x.points != null && ` (${x.points})`}
                <span className="pr-sub">{x.unit}</span>
              </td>
              <td>{x.text}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </RefSection>
  )
}

// Stratagem rows print as separate blocks, so a long table can run onto the next page.
function StratagemCols() {
  return (
    <colgroup>
      <col style={{ width: '23%' }} />
      <col style={{ width: '6%' }} />
      <col style={{ width: '31%' }} />
      <col />
    </colgroup>
  )
}

export function StratagemHead({ aside }: { aside: string | null }) {
  return (
    <RefSection title="Stratagems" aside={aside} open>
      <table className="pr-table pr-strat">
        <StratagemCols />
        <thead>
          <tr>
            <th>Stratagem</th>
            <th>CP</th>
            <th>When · Target</th>
            <th>Effect</th>
          </tr>
        </thead>
      </table>
    </RefSection>
  )
}

export function StratagemRow({ s, first, last }: { s: Stratagem; first: boolean; last: boolean }) {
  const when = [s.when, s.target].filter(Boolean).join(' · ')
  const timing = [turnLabel(s.turn), limitLabel(s.limit)].filter(Boolean).join(' · ')
  return (
    <div className={`pr-body pr-strat-row${first ? ' pr-first' : ''}${last ? ' pr-last' : ''}`}>
      <table className="pr-table pr-strat">
        <StratagemCols />
        <tbody>
          <tr>
            <td className="pr-nm">
              {s.name}
              {s.type && <span className="pr-sub">{s.type}</span>}
              {timing && <span className="pr-sub">{timing}</span>}
            </td>
            <td>{s.cp && <span className="pr-cp">{s.cp}</span>}</td>
            <td>{when}</td>
            <td>
              <Lead line={s.effect ?? ''} />
              {s.restrictions && (
                <span className="pr-sub">
                  <b>Restrictions:</b> {s.restrictions}
                </span>
              )}
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  )
}

// Where the packs came from and when they last changed.
export function Sources({ lines }: { lines: string[] }) {
  return (
    <div className="pr-src">
      {lines.map((l, i) => (
        <p key={i}>{l}</p>
      ))}
    </div>
  )
}

export function Lookup({ rows }: { rows: LookupRow[] }) {
  return (
    <RefSection title="Quick lookup" aside="for stratagem and rule targets">
      <div className="pr-kv">
        {rows.map((r, i) => (
          <div className="pr-kv-row" key={i}>
            <div className="pr-k">{r.label}</div>
            <div>
              {r.parts.map((p, j) => (
                <span key={j}>
                  {j > 0 && ' · '}
                  {p.lead && <b>{p.lead}: </b>}
                  {p.text}
                </span>
              ))}
            </div>
          </div>
        ))}
      </div>
    </RefSection>
  )
}
