import type { ArmyList, ListEntry } from '../lib/lists'
import { entryTree, type EntryItem } from '../lists/entryTree'

export interface PrintRow {
  entry: ListEntry
  // The bodyguard this leader leads.
  leads?: string
  // Shown indented under the leaders before it.
  bodyguard?: boolean
  // The transport this unit starts in.
  embarkedIn?: string
}

export interface PrintGroup {
  key: string
  rows: PrintRow[]
}

export interface PrintSection {
  name: string
  groups: PrintGroup[]
}

// Leaders first, then the bodyguard they lead, as printed rosters show them.
function groupOf(item: EntryItem, embarkedIn?: string): PrintGroup {
  const leaders = item.attached.map((a) => ({ entry: a, leads: item.entry.name, embarkedIn }))
  return {
    key: item.entry.id,
    rows: [...leaders, { entry: item.entry, bodyguard: leaders.length > 0, embarkedIn }],
  }
}

// A list's units by section, each leader group together and passengers after their transport.
export function printSections(list: ArmyList): PrintSection[] {
  return entryTree(list).sections.map((s) => ({
    name: s.force.name,
    groups: s.items.flatMap((item) => [groupOf(item), ...item.passengers.map((p) => groupOf(p, item.entry.name))]),
  }))
}

export const hasKeyword = (e: ListEntry, word: string) =>
  [...(e.datasheet?.keywords ?? []), ...(e.datasheet?.factionKeywords ?? [])].some((k) => k.toLowerCase() === word)

export const abilityNames = (e: ListEntry) => (e.datasheet?.abilities ?? []).map((a) => a.name).filter(Boolean)

export const wargearLines = (e: ListEntry) =>
  (e.wargear ?? '')
    .split('\n')
    .map((l) => l.trim())
    .filter(Boolean)

// "1 Aspiring Sorcerer: pistol, curse" splits into a bold lead and the rest.
export function splitLead(line: string): [string | null, string] {
  const m = /^([^:]{1,40}):\s*(.+)$/.exec(line)
  return m ? [m[1], m[2]] : [null, line]
}

export const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

export const pointsText = (n: number) => n.toLocaleString('en-US')
