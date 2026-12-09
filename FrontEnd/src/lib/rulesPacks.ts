import type { GameSystem } from './gameSystems'
import { send } from './lists'

// A player's own notes on an army's rules for one game system, printed on the
// reference sheet of any list that picks it. Nothing is checked against the game.

// The phase tag for anything usable in any phase or when triggered.
export const ANY_PHASE = 'Any'

// Where a pack or item was copied from. Retrieved is a date, YYYY-MM-DD.
export interface PackSource {
  name: string | null
  url: string | null
  retrieved: string | null
  version: string | null
}

export interface PackRule {
  name: string
  // e.g. "Army rule" or "Detachment rule".
  kind: string | null
  // Only lists with this detachment print it; null for every list.
  detachment: string | null
  // Shown beside the name: who has it, or when it's used.
  summary: string | null
  // A phase name or "Any"; puts it on the turn checklist.
  phase: string | null
  text: string | null
  steps: string[]
  // Table header; empty prints the rows without one.
  columns: string[]
  rows: string[][]
  note: string | null
  // How often it can be used, e.g. "Each ability once per battle".
  usage?: string | null
  // "building" rules show while building the list and never print.
  use?: 'sheet' | 'building'
  // Prints only for lists in one of these; empty for every mode.
  gameModes?: string[]
  source?: PackSource | null
}

export interface Stratagem {
  name: string
  type: string | null
  cp: string | null
  detachment: string | null
  // The first of phases, kept for older readers.
  phase: string | null
  phases?: string[]
  // "yours", "opponents" or "either".
  turn?: string | null
  // "phase", "turn", "round" or "battle": once per that.
  limit?: string | null
  when: string | null
  target: string | null
  effect: string | null
  restrictions?: string | null
  gameModes?: string[]
  source?: PackSource | null
}

export interface ChecklistLine {
  phase: string
  text: string
  detachment?: string | null
  gameModes?: string[]
}

// A detachment the pack declares, for the list check.
export interface PackDetachment {
  name: string
  points: number | null
  tags: string[]
  // Detachment names or tags a list can't take alongside it.
  cantCombineWith: string[]
  gameModes: string[]
  note: string | null
  source?: PackSource | null
}

// Linked to a unit's enhancement by name.
export interface PackEnhancement {
  name: string
  points: number | null
  detachment: string | null
  // Who can take it, as printed.
  bearer: string | null
  // Keywords a bearer's datasheet needs.
  bearerKeywords: string[]
  effect: string | null
  // Bought for a unit rather than given to a character.
  upgrade: boolean
  gameModes: string[]
  source?: PackSource | null
}

// A detachment the pack declares or its items name, with how many of each.
export interface DetachmentUse {
  name: string
  rules: number
  stratagems: number
  enhancements: number
  declared: boolean
}

export interface RulesPack {
  id: string
  gameSystemKey: string
  name: string
  // Abbreviations and other header notes.
  legend: string | null
  rules: PackRule[]
  stratagems: Stratagem[]
  checklist: ChecklistLine[]
  lookupKeywords: string[]
  source: PackSource | null
  detachments: PackDetachment[]
  enhancements: PackEnhancement[]
  // How many of the owner's lists use it.
  listCount: number
  updatedAt: string
  // Detachments it declares or its items name, in first-use order.
  detachmentsUsed?: DetachmentUse[]
}

export type RulesPackFields = Pick<
  RulesPack,
  'gameSystemKey' | 'name' | 'legend' | 'rules' | 'stratagems' | 'checklist' | 'lookupKeywords' | 'source' | 'detachments' | 'enhancements'
>

export interface PackWarning {
  kind: string
  subject: string
  suggestion: string | null
  message: string
}

export interface RulesPackCheck {
  listId: string
  packs: { id: string; name: string }[]
  listDetachments: string[]
  packDetachments: DetachmentUse[]
  warnings: PackWarning[]
}

export function getRulesPacks(system?: string): Promise<RulesPack[]> {
  return send<RulesPack[]>(`/api/rules-packs${system ? `?system=${encodeURIComponent(system)}` : ''}`, 'GET')
}

export function getRulesPack(id: string): Promise<RulesPack> {
  return send<RulesPack>(`/api/rules-packs/${id}`, 'GET')
}

export function createRulesPack(fields: RulesPackFields): Promise<RulesPack> {
  return send<RulesPack>('/api/rules-packs', 'POST', fields)
}

export function updateRulesPack(id: string, fields: RulesPackFields): Promise<RulesPack> {
  return send<RulesPack>(`/api/rules-packs/${id}`, 'PUT', fields)
}

// Takes the pack out of any lists that use it first.
export function deleteRulesPack(id: string): Promise<void> {
  return send<unknown>(`/api/rules-packs/${id}?clearLists=true`, 'DELETE').then(() => undefined)
}

export function checkRulesPacks(listId: string): Promise<RulesPackCheck> {
  return send<RulesPackCheck>(`/api/lists/${listId}/rules-pack/check`, 'GET')
}

// Phase tag choices: the system's phases, then Any, plus a saved tag the system no longer has.
export function phaseOptions(system: GameSystem, current?: string | null): string[] {
  const options = [...system.phases, ANY_PHASE]
  const tag = current?.trim()
  return tag && !options.some((o) => o.toLowerCase() === tag.toLowerCase()) ? [...options, tag] : options
}

export const phaseLabel = (phase: string) => (phase.toLowerCase() === ANY_PHASE.toLowerCase() ? 'Any phase' : `${phase} phase`)

// How pack names match, as on the server: lower case, single spaces, plain quotes and dashes.
export function packKey(name: string | null | undefined): string {
  return (name ?? '')
    .normalize('NFKC')
    .replace(/[\u2018\u2019\u02BC`]/g, "'")
    .replace(/[\u201C\u201D]/g, '"')
    .replace(/[\u2010-\u2014]/g, '-')
    .trim()
    .replace(/\s+/g, ' ')
    .toLowerCase()
}

// Whether a pack item prints for a list with these detachments.
export function forDetachments(item: { detachment?: string | null }, names: string[]): boolean {
  const d = packKey(item.detachment)
  return !d || names.some((n) => packKey(n) === d)
}

// Whether a pack item prints for a list in this game mode (null for standard play).
export function forMode(item: { gameModes?: string[] }, mode: string | null | undefined): boolean {
  const modes = item.gameModes ?? []
  return modes.length === 0 || (!!packKey(mode) && modes.some((m) => packKey(m) === packKey(mode)))
}

export const stratagemPhases = (s: Stratagem): string[] => (s.phases && s.phases.length > 0 ? s.phases : s.phase ? [s.phase] : [])

const TURNS: Record<string, string> = { yours: 'Your turn', opponents: "Opponent's turn", either: 'Either turn' }
const LIMITS: Record<string, string> = { phase: 'Once per phase', turn: 'Once per turn', round: 'Once per battle round', battle: 'Once per battle' }
export const turnLabel = (turn: string | null | undefined) => (turn ? (TURNS[turn] ?? turn) : null)
export const limitLabel = (limit: string | null | undefined) => (limit ? (LIMITS[limit] ?? limit) : null)

// Several packs read as one: the first pack's copy wins when two share an item.
export interface PackSet {
  packs: RulesPack[]
  rules: PackRule[]
  stratagems: Stratagem[]
  enhancements: PackEnhancement[]
  detachments: PackDetachment[]
  checklist: ChecklistLine[]
  lookupKeywords: string[]
  legend: string | null
}

export function mergePacks(packs: RulesPack[]): PackSet {
  const item = (x: { name: string; detachment?: string | null }) => `${packKey(x.name)}|${packKey(x.detachment)}`
  const first = <T,>(items: T[], key: (x: T) => string) => {
    const seen = new Set<string>()
    return items.filter((x) => {
      const k = key(x)
      if (seen.has(k)) return false
      seen.add(k)
      return true
    })
  }
  const all = <T,>(pick: (p: RulesPack) => T[] | undefined) => packs.flatMap((p) => pick(p) ?? [])
  const legends = first(packs.map((p) => p.legend?.trim() ?? '').filter(Boolean), packKey)
  return {
    packs,
    rules: first(all((p) => p.rules), item),
    stratagems: first(all((p) => p.stratagems), item),
    enhancements: first(all((p) => p.enhancements), item),
    detachments: first(all((p) => p.detachments), (d) => packKey(d.name)),
    checklist: first(all((p) => p.checklist), (c) => `${packKey(c.phase)}|${packKey(c.text)}|${packKey(c.detachment)}`),
    lookupKeywords: first(all((p) => p.lookupKeywords), packKey),
    legend: legends.length > 0 ? legends.join(' · ') : null,
  }
}

// The packs' text for a unit ability linked to a rule by name: text, steps, table rows and note.
export function packRuleText(set: PackSet | null, name: string): string | null {
  const rule = set?.rules.find((r) => packKey(r.name) === packKey(name))
  if (!rule) return null
  const parts = [rule.text, ...rule.steps.map((s, i) => `${i + 1}. ${s}`), ...rule.rows.map((r) => r.join(' | ')), rule.note]
  const text = parts.filter((p) => p && p.trim()).join('\n')
  return text || null
}
