import type { Datasheet, DatasheetStat, DatasheetWeapon } from '../lib/datasheet'
import { useGameSystem, type GameSystem } from '../lib/gameSystems'
import './datasheet.css'

// A typed-in datasheet laid out for reading at the table.
export function DatasheetView({ sheet, systemKey }: { sheet: Datasheet; systemKey?: string | null }) {
  const system = useGameSystem(systemKey)
  return (
    <div className="ds-view">
      {(sheet.statLines ?? []).map((l, i) => (
        <div className="dsv-line" key={i}>
          {l.name && <span className="dsv-line-name">{l.name}</span>}
          <StatRow stats={l.stats} />
        </div>
      ))}
      {weaponGroups(sheet.weapons, system).map((g) => (
        <WeaponGroup key={g.title} title={g.title} weapons={g.weapons} />
      ))}
      {sheet.abilities.length > 0 && (
        <div className="dsv-group">
          <h5>Abilities</h5>
          {sheet.abilities.map((a, i) => (
            <p className="dsv-ability" key={i}>
              {a.name && <b>{a.name}{a.text ? ': ' : ''}</b>}
              {a.text}
              {a.fromPack && <span className="dsv-from-pack"> (rules pack)</span>}
            </p>
          ))}
        </div>
      )}
      {(sheet.keywords.length > 0 || sheet.factionKeywords.length > 0) && (
        <div className="dsv-group dsv-keywords">
          {sheet.factionKeywords.length > 0 && (
            <p>
              <span className="dsv-kw-label">Faction</span> {sheet.factionKeywords.join(', ')}
            </p>
          )}
          {sheet.keywords.length > 0 && (
            <p>
              <span className="dsv-kw-label">Keywords</span> {sheet.keywords.join(', ')}
            </p>
          )}
        </div>
      )}
    </div>
  )
}

function StatRow({ stats, small }: { stats: DatasheetStat[]; small?: boolean }) {
  return (
    <div className={`dsv-stats${small ? ' small' : ''}`}>
      {stats.map((s, i) => (
        <div className="dsv-stat" key={i}>
          <span className="dsv-stat-label">{s.label}</span>
          <span className="dsv-stat-value">{s.value}</span>
        </div>
      ))}
    </div>
  )
}

function WeaponGroup({ title, weapons }: { title: string; weapons: DatasheetWeapon[] }) {
  return (
    <div className="dsv-group">
      <h5>{title}</h5>
      {weapons.map((w, i) => (
        <div className="dsv-weapon" key={i}>
          <div className="dsv-weapon-name">
            {w.name}
            {w.carriedBy && <span className="dsv-carried">{w.carriedBy}</span>}
            {w.keywords.map((k) => (
              <span className="dsv-chip" key={k}>{k}</span>
            ))}
          </div>
          {w.stats.length > 0 && <StatRow stats={w.stats} small />}
        </div>
      ))}
    </div>
  )
}

// Weapons grouped by type: the system's types first, in its order, then any others.
function weaponGroups(weapons: DatasheetWeapon[], system: GameSystem) {
  const groups = new Map<string, { title: string; weapons: DatasheetWeapon[] }>()
  for (const t of system.weaponTypes) groups.set(t.name.toLowerCase(), { title: t.name, weapons: [] })
  for (const w of weapons) {
    const id = w.type.toLowerCase()
    if (!groups.has(id)) groups.set(id, { title: w.type || 'Weapons', weapons: [] })
    groups.get(id)!.weapons.push(w)
  }
  return [...groups.values()].filter((g) => g.weapons.length > 0)
}
