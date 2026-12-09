// A unit's typed-in datasheet. Every part is optional and nothing is checked.

export interface DatasheetStat {
  label: string
  value: string
}

// A stat line; named when models have their own profile, e.g. a sergeant.
export interface DatasheetStatLine {
  name: string
  stats: DatasheetStat[]
}

export interface DatasheetWeapon {
  name: string
  // The game system's weapon type, e.g. "Melee".
  type: string
  stats: DatasheetStat[]
  // Weapon abilities, e.g. "Devastating Wounds".
  keywords: string[]
  // Which models carry it, e.g. "9 Rubric Marines"; null for the whole unit.
  carriedBy?: string | null
}

export interface DatasheetAbility {
  name: string
  text: string | null
  // A phase name or "Any", for the reference sheet's turn checklist.
  phase?: string | null
  // The text is the rules pack rule with this name; text is then null.
  fromPack?: boolean
}

export interface Datasheet {
  statLines: DatasheetStatLine[]
  weapons: DatasheetWeapon[]
  abilities: DatasheetAbility[]
  keywords: string[]
  factionKeywords: string[]
}

export interface Enhancement {
  name: string
  points: number | null
  // What it does, as the player copied it for reference.
  text?: string | null
}

export const emptyDatasheet = (): Datasheet => ({ statLines: [], weapons: [], abilities: [], keywords: [], factionKeywords: [] })

export function isEmptyDatasheet(d: Datasheet | null | undefined): boolean {
  return (
    !d ||
    ((d.statLines ?? []).every((l) => l.stats.every((s) => !s.value.trim())) &&
      d.weapons.length === 0 &&
      d.abilities.length === 0 &&
      d.keywords.length === 0 &&
      d.factionKeywords.length === 0)
  )
}

// Comma or newline separated text to a clean keyword list.
export function splitKeywords(text: string): string[] {
  const seen = new Set<string>()
  const out: string[] = []
  for (const raw of text.split(/[,;\n]/)) {
    const k = raw.trim()
    if (k && !seen.has(k.toLowerCase())) {
      seen.add(k.toLowerCase())
      out.push(k)
    }
  }
  return out
}

export const enhancementPoints = (list: Enhancement[]) => list.reduce((n, e) => n + (e.points ?? 0), 0)
