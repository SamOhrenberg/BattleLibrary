import type { DatasheetStat, DatasheetWeapon } from '../lib/datasheet'
import { weaponColumns, type GameSystem } from '../lib/gameSystems'
import type { ListEntry } from '../lib/lists'
import { plural, splitLead, wargearLines, type PrintRow } from './units'

// Text kept in the list's rules packs, by name.
export interface PackText {
  ability: (name: string) => string | null
  enhancement: (name: string) => string | null
}

export function DatasheetCard({
  row,
  system,
  usesPoints,
  ledBy,
  packText,
}: {
  row: PrintRow
  system: GameSystem
  usesPoints: boolean
  ledBy: string[]
  packText: PackText
}) {
  const e: ListEntry = row.entry
  const sheet = e.datasheet
  const meta = [
    e.modelCount != null ? plural(e.modelCount, 'model', 'models') : null,
    row.leads ? `Leads ${row.leads}` : null,
    ledBy.length > 0 ? `Led by ${ledBy.join(', ')}` : null,
    row.embarkedIn ? `Starts in ${row.embarkedIn}` : null,
    e.enhancements.length > 0
      ? `${system.enhancementLabel}: ${e.enhancements.map((x) => `${x.name}${x.points != null ? ` (${x.points})` : ''}`).join(', ')}`
      : null,
  ].filter(Boolean)
  // Pack-linked abilities print the pack rule's text.
  const abilities = (sheet?.abilities ?? []).map((a) => (a.fromPack ? { ...a, text: packText.ability(a.name) } : a))
  const plain = abilities.filter((a) => a.name && !a.text)
  const full = abilities.filter((a) => a.text)
  const enhText = e.enhancements.map((x) => ({ ...x, text: x.text || packText.enhancement(x.name) })).filter((x) => x.text)

  return (
    <article className="pd-card">
      <div className="pd-hd">
        <span className="pd-nm">{e.name}</span>
        {usesPoints && <span className="pd-pts">{e.cost} pts</span>}
      </div>
      {(meta.length > 0 || e.isWarlord) && (
        <div className="pd-meta">
          {meta.join(' · ')}
          {e.isWarlord && <span className="ps-tag">Warlord</span>}
        </div>
      )}
      {sheet && sheet.statLines.length > 0 && <Stats lines={sheet.statLines} system={system} />}
      {sheet && sheet.weapons.length > 0 && <Weapons weapons={sheet.weapons} system={system} />}
      {!sheet && wargearLines(e).length > 0 && (
        <div className="pd-ab">
          {wargearLines(e).map((line, i) => {
            const [lead, rest] = splitLead(line)
            return (
              <div className="pd-ln" key={i}>
                {lead && <b>{lead}: </b>}
                {rest}
              </div>
            )
          })}
        </div>
      )}
      {(plain.length > 0 || full.length > 0 || enhText.length > 0 || e.notes) && (
        <div className="pd-ab">
          {plain.length > 0 && <div className="pd-ln pd-plain">{plain.map((a) => a.name).join(' · ')}</div>}
          {full.map((a, i) => (
            <div className="pd-ln" key={i}>
              {a.name && <b>{a.name}: </b>}
              {a.text}
            </div>
          ))}
          {enhText.map((x, i) => (
            <div className="pd-ln" key={`enh-${i}`}>
              <b>
                {x.name}
                {x.points != null && ` (${x.points})`}:{' '}
              </b>
              {x.text}
            </div>
          ))}
          {e.notes && <div className="pd-ln pd-note">{e.notes}</div>}
        </div>
      )}
      {sheet && (sheet.keywords.length > 0 || sheet.factionKeywords.length > 0) && (
        <div className="pd-kwd">
          {sheet.keywords.length > 0 && (
            <span>
              <span className="pd-lbl">Keywords:</span> {sheet.keywords.join(', ')}
            </span>
          )}
          {sheet.factionKeywords.length > 0 && (
            <span>
              <span className="pd-lbl">Faction:</span> {sheet.factionKeywords.join(', ')}
            </span>
          )}
        </div>
      )}
    </article>
  )
}

const find = (stats: DatasheetStat[], label: string) => stats.find((s) => s.label.toLowerCase() === label.toLowerCase())?.value ?? ''

// Columns in the system's order, then any others the lines use.
function labelsOf(lists: DatasheetStat[][], defaults: string[]): string[] {
  const used = new Set(lists.flatMap((l) => l.map((s) => s.label.toLowerCase())))
  const out = defaults.filter((d) => used.has(d.toLowerCase()))
  for (const l of lists) for (const s of l) if (!out.some((o) => o.toLowerCase() === s.label.toLowerCase())) out.push(s.label)
  return out
}

type StatLine = { name: string; stats: DatasheetStat[] }

const statKey = (l: StatLine) =>
  l.stats
    .map((s) => `${s.label.toLowerCase()}=${s.value.trim().toLowerCase()}`)
    .sort()
    .join('|')

// An unnamed line that repeats a named line adds nothing.
const dropRepeats = (lines: StatLine[]) =>
  lines.filter((l) => l.name || !lines.some((o) => o.name && statKey(o) === statKey(l)))

function Stats({ lines: all, system }: { lines: StatLine[]; system: GameSystem }) {
  const lines = dropRepeats(all)
  const labels = labelsOf(
    lines.map((l) => l.stats),
    system.unitStats,
  )
  const named = lines.length > 1 || lines.some((l) => l.name)
  return (
    <table className="pd-st">
      <thead>
        <tr>
          {named && <th />}
          {labels.map((l) => (
            <th key={l}>{l}</th>
          ))}
        </tr>
      </thead>
      <tbody>
        {lines.map((line, i) => (
          <tr key={i}>
            {named && <td className="pd-pn">{line.name}</td>}
            {labels.map((l) => (
              <td key={l}>{find(line.stats, l)}</td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  )
}

// One table, the system's weapon types in order; types with the same number of
// columns share a header such as "BS/WS".
function Weapons({ weapons, system }: { weapons: DatasheetWeapon[]; system: GameSystem }) {
  const order = [...system.weaponTypes.map((t) => t.name.toLowerCase())]
  for (const w of weapons) if (!order.includes(w.type.toLowerCase())) order.push(w.type.toLowerCase())
  const groups = order
    .map((type) => weapons.filter((w) => w.type.toLowerCase() === type))
    .filter((g) => g.length > 0)
    .map((g) => {
      const known = system.weaponTypes.some((t) => t.name.toLowerCase() === g[0].type.toLowerCase())
      return { weapons: g, columns: known ? weaponColumns(system, g[0].type) : labelsOf(g.map((w) => w.stats), []) }
    })
  const shared = groups.every((g) => g.columns.length === groups[0].columns.length)

  const head = (columns: string[]) => (
    <tr>
      <th className="pd-wn">Weapon</th>
      {columns.map((c, i) => (
        <th key={i}>{c}</th>
      ))}
    </tr>
  )
  const merged = shared
    ? groups[0].columns.map((_, i) => [...new Set(groups.map((g) => g.columns[i]))].join('/'))
    : []

  return (
    <table className="pd-wp">
      {shared && <thead>{head(merged)}</thead>}
      {groups.map((g, gi) => (
        <tbody key={gi} className={gi > 0 ? 'pd-mstart' : undefined}>
          {!shared && head(g.columns)}
          {g.weapons.map((w, i) => (
            <tr key={i}>
              <td className="pd-wn">
                <b>{w.name}</b>
                {w.carriedBy && <span className="pd-who">{w.carriedBy}</span>}
                {w.keywords.length > 0 && <span className="pd-kw">{w.keywords.join(', ')}</span>}
              </td>
              {g.columns.map((c, ci) => (
                <td key={ci}>{find(w.stats, c)}</td>
              ))}
            </tr>
          ))}
        </tbody>
      ))}
    </table>
  )
}
