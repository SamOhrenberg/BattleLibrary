import { splitKeywords, type Datasheet, type DatasheetStat, type Enhancement } from '../lib/datasheet'
import { weaponColumns, type GameSystem } from '../lib/gameSystems'

// Editable copy of a datasheet. Keyword lists stay as typed text until saved.
export interface SheetDraft {
  statLines: { name: string; stats: DatasheetStat[] }[]
  weapons: WeaponDraft[]
  abilities: { name: string; text: string; phase: string; fromPack?: boolean }[]
  keywords: string
  factionKeywords: string
  enhancements: { name: string; points: string; text: string }[]
}

export interface WeaponDraft {
  name: string
  type: string
  stats: DatasheetStat[]
  keywords: string
  carriedBy: string
}

export function blankStats(labels: string[]): DatasheetStat[] {
  return labels.map((label) => ({ label, value: '' }))
}

// Saved stats in the system's default column order, with blank cells for
// missing defaults and custom stats after them, so every column stays editable.
function withDefaults(saved: DatasheetStat[], labels: string[]): DatasheetStat[] {
  const rest = saved.map((s) => ({ ...s }))
  const ordered = labels.map((label) => {
    const i = rest.findIndex((s) => s.label.toLowerCase() === label.toLowerCase())
    return i >= 0 ? rest.splice(i, 1)[0] : { label, value: '' }
  })
  return [...ordered, ...rest]
}

export function sheetDraftFrom(sheet: Datasheet | null | undefined, enhancements: Enhancement[], system: GameSystem): SheetDraft {
  return {
    // A sheet with no stat lines starts with one, in the system's columns.
    statLines: sheet?.statLines?.length
      ? sheet.statLines.map((l) => ({ name: l.name, stats: withDefaults(l.stats, system.unitStats) }))
      : [{ name: '', stats: blankStats(system.unitStats) }],
    weapons: (sheet?.weapons ?? []).map((w) => ({
      name: w.name,
      type: w.type,
      stats: withDefaults(w.stats, weaponColumns(system, w.type)),
      keywords: w.keywords.join(', '),
      carriedBy: w.carriedBy ?? '',
    })),
    abilities: (sheet?.abilities ?? []).map((a) => ({ name: a.name, text: a.text ?? '', phase: a.phase ?? '', fromPack: !!a.fromPack })),
    keywords: (sheet?.keywords ?? []).join(', '),
    factionKeywords: (sheet?.factionKeywords ?? []).join(', '),
    enhancements: enhancements.map((e) => ({ name: e.name, points: e.points == null ? '' : String(e.points), text: e.text ?? '' })),
  }
}

const filledStats = (stats: DatasheetStat[]) =>
  stats.map((s) => ({ label: s.label.trim(), value: s.value.trim() })).filter((s) => s.value)

// The datasheet to save, or null when nothing was filled in.
export function sheetFromDraft(d: SheetDraft): Datasheet | null {
  const sheet: Datasheet = {
    statLines: d.statLines
      .map((l) => ({ name: l.name.trim(), stats: filledStats(l.stats) }))
      .filter((l) => l.stats.length > 0),
    weapons: d.weapons
      .filter((w) => w.name.trim())
      .map((w) => ({
        name: w.name.trim(),
        type: w.type,
        stats: filledStats(w.stats),
        keywords: splitKeywords(w.keywords),
        carriedBy: w.carriedBy.trim() || null,
      })),
    abilities: d.abilities
      .filter((a) => a.name.trim() || a.text.trim())
      .map((a) => ({ name: a.name.trim(), text: a.fromPack ? null : a.text.trim() || null, phase: a.phase || null, fromPack: !!a.fromPack })),
    keywords: splitKeywords(d.keywords),
    factionKeywords: splitKeywords(d.factionKeywords),
  }
  const empty =
    sheet.statLines.length + sheet.weapons.length + sheet.abilities.length + sheet.keywords.length + sheet.factionKeywords.length === 0
  return empty ? null : sheet
}

export function enhancementsFromDraft(d: SheetDraft): Enhancement[] {
  return d.enhancements
    .filter((e) => e.name.trim())
    .map((e) => {
      const n = parseInt(e.points, 10)
      return { name: e.name.trim(), points: Number.isNaN(n) ? null : n, text: e.text.trim() || null }
    })
}
