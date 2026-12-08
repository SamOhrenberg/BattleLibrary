import type { GameSystem } from './gameSystems'
import { send } from './lists'

// A player's own notes on an army's rules for one game system, printed on the
// reference sheet of any list that picks it. Nothing is checked against the game.

// The phase tag for anything usable in any phase or when triggered.
export const ANY_PHASE = 'Any'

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
}

export interface Stratagem {
  name: string
  type: string | null
  cp: string | null
  detachment: string | null
  phase: string | null
  when: string | null
  target: string | null
  effect: string | null
}

export interface ChecklistLine {
  phase: string
  text: string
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
  // How many of the owner's lists use it.
  listCount: number
  updatedAt: string
}

export type RulesPackFields = Pick<RulesPack, 'gameSystemKey' | 'name' | 'legend' | 'rules' | 'stratagems' | 'checklist' | 'lookupKeywords'>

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

export function deleteRulesPack(id: string): Promise<void> {
  return send<void>(`/api/rules-packs/${id}`, 'DELETE')
}

// Phase tag choices: the system's phases, then Any, plus a saved tag the system no longer has.
export function phaseOptions(system: GameSystem, current?: string | null): string[] {
  const options = [...system.phases, ANY_PHASE]
  const tag = current?.trim()
  return tag && !options.some((o) => o.toLowerCase() === tag.toLowerCase()) ? [...options, tag] : options
}

export const phaseLabel = (phase: string) => (phase.toLowerCase() === ANY_PHASE.toLowerCase() ? 'Any phase' : `${phase} phase`)

// Whether a rule or stratagem prints for a list with these detachments.
export function forDetachments(item: { detachment: string | null }, names: string[]): boolean {
  const d = item.detachment?.trim().toLowerCase()
  return !d || names.some((n) => n.trim().toLowerCase() === d)
}
