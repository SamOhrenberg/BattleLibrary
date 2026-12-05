import { useEffect, useSyncExternalStore } from 'react'
import { apiGet } from './api'

// Game systems the instance admin defines; every list and game names one by key.

export interface WeaponType {
  name: string
  columns: string[]
}

export interface BattleSize {
  name: string
  points: number
}

export interface GameSystem {
  key: string
  name: string
  sortOrder: number
  unitStats: string[]
  weaponTypes: WeaponType[]
  phases: string[]
  perPlayerTurns: boolean
  rounds: number
  // Whether games track points and CP; battle sizes only apply when they do.
  usesPoints: boolean
  battleSizes: BattleSize[]
  unitLabel: string
  unitsLabel: string
  enhancementLabel: string
  enhancementsLabel: string
  detachmentLabel: string
}

export const OTHER_SYSTEM = 'other'

const labels = { unitLabel: 'Unit', unitsLabel: 'Units', enhancementLabel: 'Enhancement', enhancementsLabel: 'Enhancements', detachmentLabel: 'Detachment' }

// Used until the server answers, matching its seeded rows.
const FALLBACK: GameSystem[] = [
  {
    key: 'wh40k',
    name: 'Warhammer 40,000',
    sortOrder: 0,
    unitStats: ['M', 'T', 'SV', 'W', 'LD', 'OC'],
    weaponTypes: [
      { name: 'Ranged', columns: ['Range', 'A', 'BS', 'S', 'AP', 'D'] },
      { name: 'Melee', columns: ['Range', 'A', 'WS', 'S', 'AP', 'D'] },
    ],
    phases: ['Command', 'Movement', 'Shooting', 'Charge', 'Fight'],
    perPlayerTurns: true,
    rounds: 5,
    usesPoints: true,
    battleSizes: [
      { name: 'Incursion', points: 1000 },
      { name: 'Strike Force', points: 2000 },
      { name: 'Onslaught', points: 3000 },
    ],
    ...labels,
  },
  {
    key: 'kill-team',
    name: 'Kill Team',
    sortOrder: 1,
    unitStats: ['APL', 'Move', 'Save', 'Wounds'],
    weaponTypes: [
      { name: 'Ranged', columns: ['A', 'Hit', 'Dmg'] },
      { name: 'Melee', columns: ['A', 'Hit', 'Dmg'] },
    ],
    phases: ['Strategy', 'Firefight'],
    perPlayerTurns: false,
    rounds: 4,
    usesPoints: false,
    battleSizes: [],
    ...labels,
    unitLabel: 'Operative',
    unitsLabel: 'Operatives',
    enhancementLabel: 'Equipment',
    enhancementsLabel: 'Equipment',
    detachmentLabel: 'Kill team',
  },
  {
    key: OTHER_SYSTEM,
    name: 'Other',
    sortOrder: 100,
    unitStats: [],
    weaponTypes: [
      { name: 'Ranged', columns: ['Range', 'A', 'Hit', 'Dmg'] },
      { name: 'Melee', columns: ['Range', 'A', 'Hit', 'Dmg'] },
    ],
    phases: [],
    perPlayerTurns: false,
    rounds: 5,
    usesPoints: true,
    battleSizes: [],
    ...labels,
  },
]

let systems: GameSystem[] = FALLBACK
let loading: Promise<void> | null = null
const listeners = new Set<() => void>()

function subscribe(listener: () => void) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

export function setGameSystems(next: GameSystem[]) {
  systems = [...next].sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name))
  listeners.forEach((l) => l())
}

// Fetches once per page load unless forced.
export function loadGameSystems(force = false): Promise<void> {
  if (!loading || force) {
    loading = apiGet<GameSystem[]>('/api/game-systems')
      .then(setGameSystems)
      .catch(() => {
        loading = null
      })
  }
  return loading
}

export function useGameSystems(): GameSystem[] {
  useEffect(() => {
    void loadGameSystems()
  }, [])
  return useSyncExternalStore(subscribe, () => systems)
}

// The system with this key, or Other.
export function getSystem(key: string | null | undefined): GameSystem {
  return systems.find((s) => s.key === key) ?? systems.find((s) => s.key === OTHER_SYSTEM) ?? FALLBACK[FALLBACK.length - 1]
}

export function useGameSystem(key: string | null | undefined): GameSystem {
  const all = useGameSystems()
  return all.find((s) => s.key === key) ?? getSystem(key)
}

export function systemName(key: string | null | undefined): string {
  return systems.find((s) => s.key === key)?.name ?? (key || 'Other')
}

// The size a new game starts on: the middle one (40k: Strike Force), or Custom.
export function defaultBattleSize(system: GameSystem): string {
  const sizes = system.battleSizes
  return sizes.length > 0 ? sizes[Math.floor((sizes.length - 1) / 2)].name : CUSTOM_SIZE
}

export const CUSTOM_SIZE = 'Custom'

// Default columns for a weapon type, or the system's first type.
export function weaponColumns(system: GameSystem, type: string): string[] {
  const t = system.weaponTypes.find((w) => w.name.toLowerCase() === type.toLowerCase())
  return (t ?? system.weaponTypes[0])?.columns ?? []
}
