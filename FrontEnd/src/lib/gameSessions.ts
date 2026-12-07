import { ApiError, authFetch } from './api'
import type { Datasheet, Enhancement } from './datasheet'
import type { Detachment } from './lists'

// Live multiplayer game sessions. Every mutating call returns the caller's view
// of the full session; real-time pushes (see gameHub) tell clients to refetch.

export type SessionStatus = 'Setup' | 'Active' | 'Finished' | 'Abandoned'
export type ParticipantStatus = 'Invited' | 'Accepted' | 'Declined' | 'Left'
export type ActionKind = 'Ability' | 'Stratagem'

export interface SessionUnit {
  id: string
  name: string
  maxModels: number
  startingModels: number
  currentModels: number
  destroyed: boolean
  isWarlord: boolean
  enhancementName: string | null
  points: number
  wargear: string[]
  datasheet: Datasheet | null
  enhancements: Enhancement[]
  // A single-model unit's wounds and how many are left; null when only models are counted.
  wounds: number | null
  woundsLeft: number | null
  statuses: UnitStatus[]
  // The bodyguard unit this one leads; the two count as one unit.
  attachedToUnitId: string | null
}

// A free-text state on a unit; clears ones go when the unit's player starts their next turn.
export interface UnitStatus {
  name: string
  clears: boolean
}

// A named source of points: a primary scoring line or a secondary.
export interface ScoreLine {
  name: string
  score: number
}

// CP in one turn of a round; turnOf is whose turn, null for the whole round.
export interface TurnCp {
  turnOf: string | null
  gained: number
  lost: number
}

export interface SessionRound {
  roundNumber: number
  // The sum of primaries when the player splits the primary score into lines.
  primaryScore: number
  primaries: ScoreLine[]
  // Totals of the round's turns. CP lost includes logged stratagem costs.
  cpGained: number
  cpLost: number
  turns: TurnCp[]
  secondaries: ScoreLine[]
  secondaryTotal: number
  roundTotal: number
}

export interface SessionAction {
  id: string
  roundNumber: number
  // The phase the game was in when logged; null for round-only games.
  phase: string | null
  // Whose turn it was when logged; null when players don't take turns.
  turnOf: string | null
  kind: ActionKind
  name: string
  cpCost: number | null
  note: string | null
  // A refunded cost no longer counts as CP lost.
  refunded: boolean
}

export interface SessionParticipant {
  id: string
  // Null for a guest: a named player with no account that the host drives.
  userId: string | null
  username: string
  status: ParticipantStatus
  seat: number
  armyListId: string | null
  factionName: string | null
  mission: string | null
  isMe: boolean
  isGuest: boolean
  // True for the caller's own seat, and for every guest seat when the caller hosts.
  canEdit: boolean
  totalScore: number
  currentCp: number
  unitsTotal: number
  unitsDestroyed: number
  units: SessionUnit[]
  rounds: SessionRound[]
  actions: SessionAction[]
  // Copied from the list when it was chosen.
  detachments: Detachment[]
  // Points outside the rounds, such as end-of-game bonuses; part of totalScore.
  bonuses: ScoreLine[]
}

export interface GameSession {
  id: string
  name: string | null
  gameSystemKey: string
  pointsLimit: number | null
  battleSize: string | null
  startingCp: number
  status: SessionStatus
  currentRound: number
  // The standard battle-round count this game runs to (4 for Kill Team, 5 for
  // 40k). The host advances up to this cap and can finish earlier to end short.
  maxRounds: number
  // Phases of a round for this system (empty: round-only), whether the host
  // tracks them, and where the game is. turnParticipantId is whose turn it is,
  // or null when players don't take turns.
  phases: string[]
  perPlayerTurns: boolean
  trackPhases: boolean
  currentPhase: number
  turnParticipantId: string | null
  // The host's pick, required to start and fixed once started. Null until
  // picked, and for older games, which run in seat order.
  firstParticipantId: string | null
  // Accepted players in turn order; the first goes first.
  turnOrder: string[]
  createdByUserId: string
  isHost: boolean
  maxParticipants: number
  startedAt: string | null
  finishedAt: string | null
  participants: SessionParticipant[]
}

export interface SessionSummary {
  id: string
  name: string | null
  gameSystemKey: string
  pointsLimit: number | null
  status: SessionStatus
  currentRound: number
  isHost: boolean
  myStatus: ParticipantStatus
  participantCount: number
  createdAt: string
}

async function send<T>(path: string, method: string, body?: unknown): Promise<T> {
  const res = await authFetch(path, {
    method,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  if (!res.ok) {
    throw await toError(res)
  }
  if (res.status === 204) {
    return undefined as T
  }
  return res.json() as Promise<T>
}

const base = '/api/game-sessions'

export const getMySessions = () => send<SessionSummary[]>(base, 'GET')

export const getSession = (id: string) => send<GameSession>(`${base}/${id}`, 'GET')

export const createSession = (body: {
  name: string | null
  gameSystemKey: string | null
  pointsLimit: number | null
  battleSize: string | null
  startingCp: number
  trackPhases: boolean
}) => send<GameSession>(base, 'POST', body)

export const inviteToSession = (id: string, username: string) =>
  send<GameSession>(`${base}/${id}/invite`, 'POST', { username })

export const respondToSession = (id: string, accept: boolean) =>
  send<GameSession>(`${base}/${id}/respond`, 'POST', { accept })

// Host-only, during setup: seat a named player with no account.
export const addGuest = (id: string, name: string) =>
  send<GameSession>(`${base}/${id}/guests`, 'POST', { name })

// participantId targets a guest seat the host drives; omitted means your own seat.
export const setSessionList = (id: string, listId: string | null, participantId?: string) =>
  send<GameSession>(`${base}/${id}/list`, 'POST', { listId, participantId })

export const leaveSession = (id: string) => send<void>(`${base}/${id}/leave`, 'POST')

// Host-only, during setup: revoke an invite or remove a joined player.
export const removeParticipant = (id: string, participantId: string) =>
  send<GameSession>(`${base}/${id}/participants/${participantId}`, 'DELETE')

export const startSession = (id: string) => send<GameSession>(`${base}/${id}/start`, 'POST')

export const advanceSession = (id: string) => send<GameSession>(`${base}/${id}/advance`, 'POST')

// Host-only, before or during play; omitted fields stay as they are.
export const setSessionOptions = (id: string, options: { firstParticipantId?: string; trackPhases?: boolean }) =>
  send<GameSession>(`${base}/${id}/options`, 'PUT', options)

// Host-only: one phase forward or back within the current round.
export const stepSession = (id: string, forward: boolean) =>
  send<GameSession>(`${base}/${id}/step`, 'POST', { forward })

export const setSessionRound = (
  id: string,
  round: number,
  body: {
    primaryScore: number
    primaries: ScoreLine[]
    turns: TurnCp[]
    secondaries: ScoreLine[]
    participantId?: string
  },
) => send<GameSession>(`${base}/${id}/rounds/${round}`, 'PUT', body)

export const updateSessionUnit = (
  id: string,
  unitId: string,
  // wounds 0 stops counting wounds; woundsLeft 0 destroys the unit; statuses replace the unit's.
  body: {
    startingModels?: number
    currentModels?: number
    destroyed?: boolean
    wounds?: number
    woundsLeft?: number
    statuses?: UnitStatus[]
  },
) => send<GameSession>(`${base}/${id}/units/${unitId}`, 'PUT', body)

export const logSessionAction = (
  id: string,
  body: {
    roundNumber: number | null
    kind: ActionKind
    name: string
    cpCost: number | null
    note: string | null
    participantId?: string
  },
) => send<GameSession>(`${base}/${id}/actions`, 'POST', body)

// A unit typed in during setup or play, for a side with no list or reinforcements.
export const addSessionUnit = (
  id: string,
  body: {
    name: string
    models: number | null
    points: number | null
    wounds?: number | null
    attachedToUnitId?: string | null
    participantId?: string
  },
) => send<GameSession>(`${base}/${id}/units`, 'POST', body)

// Attaches a leader to a bodyguard unit of the same player; null detaches it.
export const attachSessionUnit = (id: string, unitId: string, targetUnitId: string | null) =>
  send<GameSession>(`${base}/${id}/units/${unitId}/attach`, 'PUT', { targetUnitId })

export const removeSessionUnit = (id: string, unitId: string) =>
  send<GameSession>(`${base}/${id}/units/${unitId}`, 'DELETE')

export const setSessionFaction = (id: string, factionName: string | null, participantId?: string) =>
  send<GameSession>(`${base}/${id}/faction`, 'PUT', { factionName, participantId })

export const setSessionMission = (id: string, mission: string | null, participantId?: string) =>
  send<GameSession>(`${base}/${id}/mission`, 'PUT', { mission, participantId })

export const deleteSessionAction = (id: string, actionId: string) =>
  send<GameSession>(`${base}/${id}/actions/${actionId}`, 'DELETE')

// A refunded use gives its CP back to the turn it was logged in.
export const setActionRefunded = (id: string, actionId: string, refunded: boolean) =>
  send<GameSession>(`${base}/${id}/actions/${actionId}`, 'PUT', { refunded })

// Replaces a seat's points outside the rounds.
export const setSessionBonuses = (id: string, lines: ScoreLine[], participantId?: string) =>
  send<GameSession>(`${base}/${id}/bonuses`, 'PUT', { lines, participantId })

export const finishSession = (id: string) => send<GameSession>(`${base}/${id}/finish`, 'POST')

async function toError(res: Response): Promise<ApiError> {
  let message = `Request failed (${res.status})`
  try {
    const data = await res.json()
    if (data?.errors && typeof data.errors === 'object') {
      const messages = Object.values(data.errors as Record<string, string[]>).flat()
      if (messages.length > 0) message = messages.join(' ')
    } else if (typeof data?.error === 'string') {
      message = data.error
    } else if (typeof data?.title === 'string') {
      message = data.title
    }
  } catch {
    // keep generic message
  }
  return new ApiError(res.status, message)
}
