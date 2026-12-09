import type { GameSystem } from '../lib/gameSystems'
import type { ArmyList } from '../lib/lists'
import { ANY_PHASE, forDetachments, forMode, packKey, stratagemPhases, type PackSet } from '../lib/rulesPacks'
import { splitLead } from './units'

// One checklist line: a bold part, then the rest.
export interface CheckItem {
  bold: string
  rest: string
}

export interface CheckPhase {
  phase: string
  items: CheckItem[]
}

export interface LookupRow {
  label: string
  // Bold-led parts, e.g. "Ranged: Astral Blast".
  parts: { lead: string | null; text: string }[]
}

export const listDetachments = (list: ArmyList) => list.detachments.map((d) => d.name).filter(Boolean)

// The packs' items that print for this list: its detachments and game mode. Building rules never print.
export function packFor(list: ArmyList, set: PackSet | null) {
  const names = listDetachments(list)
  const shows = (x: { detachment?: string | null; gameModes?: string[] }) => forDetachments(x, names) && forMode(x, list.gameMode)
  return {
    rules: (set?.rules ?? []).filter((r) => r.use !== 'building' && shows(r)),
    stratagems: (set?.stratagems ?? []).filter(shows),
    enhancements: (set?.enhancements ?? []).filter(shows),
    checklist: (set?.checklist ?? []).filter(shows),
  }
}

// The pack enhancement a unit's enhancement links to by name, preferring one for the list's detachments.
export function packEnhancement(list: ArmyList, set: PackSet | null, name: string) {
  const matches = (set?.enhancements ?? []).filter((e) => packKey(e.name) === packKey(name))
  return matches.find((e) => forDetachments(e, listDetachments(list))) ?? matches[0] ?? null
}

// What the army can do, by phase: the pack's own lines, then tagged rules,
// unit abilities and stratagems. Phases follow the system's order, Any last.
export function turnChecklist(list: ArmyList, system: GameSystem, set: PackSet | null): CheckPhase[] {
  const order = [...system.phases, ANY_PHASE]
  const phases = new Map<string, CheckItem[]>()
  const add = (tag: string | null | undefined, item: CheckItem) => {
    const t = tag?.trim()
    if (!t) return
    const phase = order.find((p) => p.toLowerCase() === t.toLowerCase()) ?? t
    phases.set(phase, [...(phases.get(phase) ?? []), item])
  }

  const { rules, stratagems, checklist } = packFor(list, set)
  for (const line of checklist) {
    const [lead, rest] = splitLead(line.text)
    add(line.phase, lead ? { bold: `${lead}:`, rest } : { bold: '', rest })
  }
  for (const r of rules) add(r.phase, { bold: r.name || r.kind || 'Rule', rest: '' })

  // An ability several units share is listed once, naming them all.
  const abilities = new Map<string, { phase: string; name: string; units: string[] }>()
  for (const e of list.entries) {
    for (const a of e.datasheet?.abilities ?? []) {
      if (!a.phase?.trim() || !a.name.trim()) continue
      const key = `${a.phase.toLowerCase()}|${a.name.toLowerCase()}`
      const seen = abilities.get(key)
      if (seen) {
        if (!seen.units.includes(e.name)) seen.units.push(e.name)
      } else {
        abilities.set(key, { phase: a.phase, name: a.name, units: [e.name] })
      }
    }
  }
  for (const a of abilities.values()) add(a.phase, { bold: a.name, rest: `(${a.units.join(', ')})` })

  for (const s of stratagems) {
    for (const phase of stratagemPhases(s)) add(phase, { bold: s.name || 'Stratagem', rest: s.cp ? `${s.cp}CP` : '' })
  }

  const known = order.filter((p) => phases.has(p))
  const other = [...phases.keys()].filter((p) => !order.includes(p))
  const any = known.filter((p) => p === ANY_PHASE)
  return [...known.filter((p) => p !== ANY_PHASE), ...other, ...any].map((phase) => ({ phase, items: phases.get(phase)! }))
}

// "Name", or "Name (×2)" when it appears more than once.
function counted(names: string[]): string {
  const counts = new Map<string, { name: string; n: number }>()
  for (const name of names) {
    const key = name.toLowerCase()
    const c = counts.get(key)
    if (c) c.n++
    else counts.set(key, { name, n: 1 })
  }
  return [...counts.values()].map((c) => (c.n > 1 ? `${c.name} (×${c.n})` : c.name)).join(', ')
}

// For each lookup keyword: the units that have it and the weapons that have it, by type.
export function lookupRows(list: ArmyList, system: GameSystem, keywords: string[]): LookupRow[] {
  const has = (words: string[] | undefined, k: string) => (words ?? []).some((w) => w.toLowerCase() === k.toLowerCase())
  // A keyword like "Aspiring Sorcerer: Psyker" names the model that has it.
  const unitName = (e: ArmyList['entries'][number], k: string) => {
    const words = [...(e.datasheet?.keywords ?? []), ...(e.datasheet?.factionKeywords ?? [])]
    if (has(words, k)) return e.name
    const models = words.map(splitLead).filter(([lead, rest]) => lead && rest.toLowerCase() === k.toLowerCase())
    return models.length > 0 ? `${e.name} (${models.map(([lead]) => lead).join(', ')})` : null
  }
  const typeOrder = system.weaponTypes.map((t) => t.name.toLowerCase())
  return keywords.flatMap((k) => {
    const units = list.entries.map((e) => unitName(e, k)).filter((n): n is string => n !== null)
    const byType = new Map<string, string[]>()
    for (const e of list.entries) {
      for (const w of e.datasheet?.weapons ?? []) {
        if (!has(w.keywords, k)) continue
        const type = w.type || 'Weapons'
        byType.set(type, [...(byType.get(type) ?? []), w.name])
      }
    }
    const types = [...byType.keys()].sort((a, b) => rank(typeOrder, a) - rank(typeOrder, b))
    const rows: LookupRow[] = []
    if (units.length > 0) rows.push({ label: `${k} ${system.unitsLabel.toLowerCase()}`, parts: [{ lead: null, text: counted(units) }] })
    if (types.length > 0) {
      rows.push({
        label: `${k} weapons`,
        parts: types.map((t) => ({ lead: types.length > 1 || t !== 'Weapons' ? t : null, text: counted(byType.get(t)!) })),
      })
    }
    return rows.length > 0 ? rows : [{ label: k, parts: [{ lead: null, text: 'None in this list' }] }]
  })
}

const rank = (order: string[], type: string) => {
  const i = order.indexOf(type.toLowerCase())
  return i < 0 ? order.length : i
}
