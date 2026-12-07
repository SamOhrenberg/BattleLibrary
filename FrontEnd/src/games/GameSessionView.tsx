import { useCallback, useEffect, useState } from 'react'
import { ApiError } from '../lib/api'
import { getLists, getList, type ArmyListSummary, type ArmyList } from '../lib/lists'
import { PlayView } from '../lists/PlayView'
import { DatasheetView } from '../lists/DatasheetView'
import { getFriends, searchUsers, type Friend, type UserSearchResult } from '../lib/social'
import { joinSessionGroup, leaveSessionGroup, onSessionUpdated } from '../lib/gameHub'
import { systemName, useGameSystem, useGameSystems } from '../lib/gameSystems'
import { useToast } from '../ui/Toast'
import {
  addGuest,
  addSessionUnit,
  attachSessionUnit,
  removeSessionUnit,
  setSessionFaction,
  setSessionMission,
  advanceSession,
  deleteSessionAction,
  finishSession,
  getSession,
  inviteToSession,
  leaveSession,
  logSessionAction,
  removeParticipant,
  respondToSession,
  setActionRefunded,
  setSessionBonuses,
  setSessionList,
  setSessionOptions,
  setSessionRound,
  startSession,
  stepSession,
  updateSessionUnit,
  type ActionKind,
  type GameSession,
  type SessionParticipant,
  type SessionUnit,
  type ScoreLine,
  type TurnCp,
  type UnitStatus,
} from '../lib/gameSessions'
import './games.css'

export function GameSessionView({ sessionId, onExit }: { sessionId: string; onExit: () => void }) {
  const [session, setSession] = useState<GameSession | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [playList, setPlayList] = useState<ArmyList | null>(null)

  async function openPlayView(listId: string) {
    setError(null)
    try {
      setPlayList(await getList(listId))
    } catch {
      setError('Could not open the play view.')
    }
  }

  useGameSystems()
  const reload = useCallback(async () => {
    try {
      setSession(await getSession(sessionId))
    } catch (err) {
      setError(err instanceof ApiError && err.status === 404 ? 'This game is no longer available.' : 'Could not load the game.')
    }
  }, [sessionId])

  useEffect(() => {
    void reload()
    void joinSessionGroup(sessionId).catch(() => {})
    const off = onSessionUpdated((id) => {
      if (id === sessionId) void reload()
    })
    return () => {
      off()
      void leaveSessionGroup(sessionId)
    }
  }, [sessionId, reload])

  if (!session) {
    return (
      <section className="card">
        <button className="btn" onClick={onExit}>Back</button>
        <p className="hint">{error ?? 'Loading…'}</p>
      </section>
    )
  }

  const me = session.participants.find((p) => p.isMe) ?? null

  async function act(fn: () => Promise<GameSession | void>): Promise<boolean> {
    setError(null)
    try {
      const next = await fn()
      if (next) setSession(next)
      else onExit()
      return true
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong.')
      return false
    }
  }

  return (
    <section className="card">
      <div className="lists-head">
        <h2>{session.name || 'Live game'}</h2>
        <div className="lists-actions">
          {me?.armyListId && (
            <button className="play-btn" onClick={() => void openPlayView(me.armyListId!)}>
              <span aria-hidden="true">▶</span> Play view
            </button>
          )}
          <button className="btn" onClick={onExit}>Back</button>
        </div>
      </div>

      <div className="session-meta">
        <span className={`status-pill s-${session.status.toLowerCase()}`}>{statusLabel(session)}</span>
        {session.battleSize && <span className="status-pill">{session.battleSize}</span>}
        {session.pointsLimit != null && <span className="status-pill">{session.pointsLimit} pts</span>}
        {session.gameSystemKey && <span className="status-pill">{systemName(session.gameSystemKey)}</span>}
      </div>

      {error && <p className="builder-error">{error}</p>}

      {session.status === 'Setup' && (
        <SetupView session={session} me={me} act={act} onUpdated={setSession} />
      )}
      {session.status === 'Active' && me && <ActiveView session={session} me={me} act={act} setError={setError} />}
      {(session.status === 'Finished' || session.status === 'Abandoned') && <FinishedView session={session} />}

      {playList && (
        <PlayView
          list={playList}
          context={[session.name, session.status === 'Active' ? statusLabel(session) : null].filter(Boolean).join(' · ')}
          onClose={() => setPlayList(null)}
        />
      )}
    </section>
  )
}

function statusLabel(s: GameSession): string {
  if (s.status === 'Active') return `Round ${s.currentRound} of ${s.maxRounds}`
  if (s.status === 'Setup') return 'Setting up'
  if (s.status === 'Finished') return 'Finished'
  return 'Abandoned'
}

// ---------- Setup ----------

function SetupView({
  session,
  me,
  act,
  onUpdated,
}: {
  session: GameSession
  me: SessionParticipant | null
  act: (fn: () => Promise<GameSession | void>) => Promise<boolean>
  onUpdated: (s: GameSession) => void
}) {
  const [lists, setLists] = useState<ArmyListSummary[]>([])
  const accepted = session.participants.filter((p) => p.status === 'Accepted')
  const guests = accepted.filter((p) => p.isGuest && p.canEdit)
  const acceptedCount = accepted.length
  const invitedCount = session.participants.filter((p) => p.status === 'Invited').length
  // Mirrors the server's start check so a disabled Start explains itself. Lists
  // are optional: a side without one adds units as it plays.
  const notReady =
    acceptedCount < 2
      ? 'Needs at least two players who have accepted.'
      : !session.firstParticipantId
        ? 'Pick who goes first.'
        : null

  useEffect(() => {
    if (me && me.status === 'Accepted') getLists().then(setLists).catch(() => {})
  }, [me])

  // Any list can be brought; lists for this game's system come first.
  const usableLists = [...lists].sort(
    (a, b) => Number(b.gameSystemKey === session.gameSystemKey) - Number(a.gameSystemKey === session.gameSystemKey),
  )

  return (
    <div className="session-body">
      <div className="session-layout">
        <div className="session-main">
      <div>
        <h3 className="section-title">
          Players ({acceptedCount} joined{invitedCount > 0 ? ` · ${invitedCount} invited` : ''})
        </h3>
        <ul className="people-list">
          {session.participants
            .filter((p) => p.status !== 'Declined' && p.status !== 'Left')
            .map((p) => (
              <li className="person-row" key={p.id}>
                <span className="person-tap" style={{ cursor: 'default' }}>
                  <span className="avatar">{p.username.slice(0, 2)}</span>
                  <span className="person-main">
                    <span className="person-name">
                      {p.username}
                      {p.userId === session.createdByUserId ? ' · host' : ''}
                      {p.isMe ? ' (you)' : ''}
                    </span>
                    <span className="person-sub">
                      {p.isGuest ? 'guest · ' : ''}
                      {p.status === 'Invited' ? 'awaiting reply' : armySummary(p)}
                    </span>
                  </span>
                </span>
                <span className={`status-pill s-${p.status.toLowerCase()}${p.status === 'Accepted' && hasArmy(p) ? ' s-ready' : ''}`}>
                  {p.status === 'Invited' ? 'Invited' : hasArmy(p) ? 'Ready' : 'Joined'}
                </span>
                {session.isHost && !p.isMe && (
                  <button
                    type="button"
                    className="remove-btn"
                    aria-label={p.status === 'Invited' ? `Revoke invite for ${p.username}` : `Remove ${p.username}`}
                    onClick={() => {
                      const ok = window.confirm(
                        p.status === 'Invited'
                          ? `Revoke the invite for ${p.username}?`
                          : p.isGuest
                            ? `Remove guest ${p.username}?`
                            : `Remove ${p.username} from this game?`,
                      )
                      if (ok) void act(() => removeParticipant(session.id, p.id))
                    }}
                  >
                    ×
                  </button>
                )}
              </li>
            ))}
        </ul>
      </div>

      <GameOptions session={session} act={act} />

      {me?.status === 'Invited' && (
        <div className="invite-actions">
          <p className="empty-note">You've been invited to this game.</p>
          <div className="create-actions">
            <button className="btn btn-primary" onClick={() => act(() => respondToSession(session.id, true))}>Accept</button>
            <button className="btn" onClick={() => act(() => respondToSession(session.id, false))}>Decline</button>
          </div>
        </div>
      )}

      {me?.status === 'Accepted' && (
        <ArmyPicker session={session} seat={me} lists={usableLists} act={act} />
      )}
      {guests.map((g) => (
        <ArmyPicker key={g.id} session={session} seat={g} lists={usableLists} act={act} />
      ))}

        </div>

        {session.isHost && (
          <aside className="session-aside">
            <GuestAdder session={session} onUpdated={onUpdated} />
            <InvitePicker session={session} onUpdated={onUpdated} />
          </aside>
        )}
      </div>

      {session.isHost && notReady && <p className="field-hint">{notReady}</p>}
      <div className="create-actions">
        {session.isHost && (
          <button className="btn btn-primary" disabled={!!notReady} onClick={() => act(() => startSession(session.id))}>
            Start game
          </button>
        )}
        <button
          className={session.isHost ? 'btn btn-danger' : 'btn'}
          onClick={() => {
            const label = session.name || 'this game'
            const ok = window.confirm(
              session.isHost ? `Cancel "${label}" for everyone? This can't be undone.` : `Leave "${label}"?`,
            )
            if (ok) void act(() => leaveSession(session.id).then(() => undefined))
          }}
        >
          {session.isHost ? 'Cancel game' : 'Leave'}
        </button>
      </div>
    </div>
  )
}

const hasArmy = (p: SessionParticipant) => p.armyListId != null || p.units.length > 0

function armySummary(p: SessionParticipant): string {
  const faction = p.factionName ? `${p.factionName} · ` : ''
  if (p.armyListId) return `${faction}list ready`
  if (p.units.length > 0) return `${faction}${p.unitsTotal} unit${p.unitsTotal === 1 ? '' : 's'}, no list`
  return `${faction}no list: adds units in play`
}

// List choice and starting models for one seat: your own, or a guest's when hosting.
// A guest brings one of the host's lists. Without a list, units are typed in.
function ArmyPicker({
  session,
  seat,
  lists,
  act,
}: {
  session: GameSession
  seat: SessionParticipant
  lists: ArmyListSummary[]
  act: (fn: () => Promise<GameSession | void>) => Promise<boolean>
}) {
  const target = seat.isMe ? undefined : seat.id
  return (
    <div>
      <h3 className="section-title">{seat.isMe ? 'Your army' : `${seat.username}'s army`}</h3>
      <label className="create-form">
        <select
          aria-label={seat.isMe ? 'Your army list' : `${seat.username}'s army list`}
          value={seat.armyListId ?? ''}
          onChange={(e) => act(() => setSessionList(session.id, e.target.value || null, target))}
        >
          <option value="">No list: add units as you play</option>
          {lists.map((l) => (
            <option key={l.id} value={l.id}>
              {l.name}{l.factionName ? ` · ${l.factionName}` : ''}{l.total > 0 ? ` (${l.total} pts)` : ''}
            </option>
          ))}
        </select>
      </label>
      {!seat.armyListId && (
        <FactionField
          key={seat.factionName ?? ''}
          initial={seat.factionName ?? ''}
          label={seat.isMe ? 'Your faction' : `${seat.username}'s faction`}
          onSave={(v) => act(() => setSessionFaction(session.id, v || null, target))}
        />
      )}
      <FactionField
        key={`mission-${seat.mission ?? ''}`}
        initial={seat.mission ?? ''}
        label={seat.isMe ? 'Your mission' : `${seat.username}'s mission`}
        placeholder="Mission (optional)"
        maxLength={120}
        onSave={(v) => act(() => setSessionMission(session.id, v || null, target))}
      />
      {seat.units.length > 0 && (
        <>
          {seat.armyListId && <p className="empty-note left">Models default to the list. You can bring fewer, not more.</p>}
          <ul className="unit-list">
            {orderUnits(seat.units).map(({ unit: u, attached }) => (
              <li className={`unit-row${attached ? ' attached' : ''}`} key={u.id}>
                <span className="unit-link">{u.name}</span>
                {u.maxModels === 1 ? (
                  <span className="step-fixed">1 model</span>
                ) : (
                  <Stepper
                    value={u.startingModels}
                    min={1}
                    max={u.maxModels > 0 ? u.maxModels : undefined}
                    onChange={(v) => act(() => updateSessionUnit(session.id, u.id, { startingModels: v }))}
                    suffix={u.maxModels > 1 ? `/ ${u.maxModels}` : u.startingModels === 1 ? 'model' : 'models'}
                  />
                )}
                {u.startingModels === 1 && (
                  <WoundsField
                    key={`w-${u.wounds ?? ''}`}
                    unit={u}
                    onSave={(w) => act(() => updateSessionUnit(session.id, u.id, { wounds: w }))}
                  />
                )}
                <button
                  type="button"
                  className="icon-btn"
                  aria-label={`Remove ${u.name}`}
                  onClick={() => act(() => removeSessionUnit(session.id, u.id))}
                >
                  ×
                </button>
                {(u.startingModels === 1 || attached) && (
                  <AttachSelect
                    units={seat.units}
                    unit={u}
                    onChange={(to) => act(() => attachSessionUnit(session.id, u.id, to))}
                  />
                )}
              </li>
            ))}
          </ul>
        </>
      )}
      <AddUnitForm
        targets={attachTargets(seat.units, null)}
        onAdd={(unit) => act(() => addSessionUnit(session.id, { ...unit, participantId: target }))}
      />
    </div>
  )
}

// Seats a player with no account, for games run on one device.
function GuestAdder({ session, onUpdated }: { session: GameSession; onUpdated: (s: GameSession) => void }) {
  const toast = useToast()
  const [name, setName] = useState('')
  const [guestError, setGuestError] = useState<string | null>(null)
  const [sending, setSending] = useState(false)

  async function add() {
    const n = name.trim()
    if (!n) return
    setGuestError(null)
    setSending(true)
    try {
      onUpdated(await addGuest(session.id, n))
      setName('')
      toast.push(`Added ${n}`, 'success')
    } catch (err) {
      setGuestError(err instanceof ApiError ? err.message : 'Could not add the guest.')
    } finally {
      setSending(false)
    }
  }

  return (
    <div>
      <h3 className="section-title">Add a guest</h3>
      <form
        className="invite-row"
        onSubmit={(e) => {
          e.preventDefault()
          void add()
        }}
      >
        <input
          className="search-box"
          placeholder="Name"
          aria-label="Guest name"
          aria-invalid={!!guestError}
          aria-describedby={guestError ? 'guest-error' : undefined}
          value={name}
          maxLength={60}
          onChange={(e) => {
            setName(e.target.value)
            setGuestError(null)
          }}
          autoComplete="off"
          enterKeyHint="done"
        />
        <button className="btn" type="submit" disabled={sending || !name.trim()}>
          {sending ? 'Adding…' : 'Add'}
        </button>
      </form>
      {guestError ? (
        <p className="field-error" id="guest-error" role="alert">{guestError}</p>
      ) : (
        <p className="field-hint">No account needed. You fill in their side of the game.</p>
      )}
    </div>
  )
}

// Invite lookup: friends first, then public players, with a text fallback so a
// private-profile player can still be invited by exact username.
function InvitePicker({
  session,
  onUpdated,
}: {
  session: GameSession
  onUpdated: (s: GameSession) => void
}) {
  const toast = useToast()
  const [query, setQuery] = useState('')
  const [inviteError, setInviteError] = useState<string | null>(null)
  const [sending, setSending] = useState(false)
  const [friends, setFriends] = useState<Friend[]>([])
  const [results, setResults] = useState<UserSearchResult[]>([])

  useEffect(() => {
    getFriends().then(setFriends).catch(() => {})
  }, [])

  useEffect(() => {
    const q = query.trim()
    if (q.length < 1) {
      setResults([])
      return
    }
    const handle = setTimeout(() => {
      searchUsers(q)
        .then(setResults)
        .catch(() => setResults([]))
    }, 250)
    return () => clearTimeout(handle)
  }, [query])

  const term = query.trim().toLowerCase()
  const taken = new Set(
    session.participants
      .filter((p) => p.status !== 'Declined' && p.status !== 'Left')
      .map((p) => p.username.toLowerCase()),
  )
  const friendMatches = friends.filter(
    (f) => !taken.has(f.username.toLowerCase()) && (term === '' || f.username.toLowerCase().includes(term)),
  )
  const publicMatches = results.filter(
    (r) => r.friendshipStatus !== 'friends' && r.visibility === 'Public' && !taken.has(r.username.toLowerCase()),
  )

  async function invite(username: string) {
    setInviteError(null)
    setSending(true)
    try {
      const next = await inviteToSession(session.id, username)
      onUpdated(next)
      setQuery('')
      // Server matching is case-insensitive; show the stored spelling.
      const key = username.trim().replace(/^@\s*/, '').toLowerCase()
      const added = next.participants.find((p) => p.username.toLowerCase() === key)
      toast.push(`Invited ${added?.username ?? username}`, 'success')
    } catch (err) {
      setInviteError(
        err instanceof ApiError && err.status === 404
          ? `No player named "${username.trim()}".`
          : err instanceof ApiError
            ? err.message
            : 'Could not send the invite.',
      )
    } finally {
      setSending(false)
    }
  }

  return (
    <div>
      <h3 className="section-title">Invite players</h3>
      <form
        className="invite-row"
        onSubmit={(e) => {
          e.preventDefault()
          const name = query.trim()
          if (name) void invite(name)
        }}
      >
        <input
          className="search-box"
          placeholder="Username"
          aria-label="Username to invite"
          aria-invalid={!!inviteError}
          aria-describedby={inviteError ? 'invite-error' : undefined}
          value={query}
          onChange={(e) => {
            setQuery(e.target.value)
            setInviteError(null)
          }}
          autoCapitalize="none"
          autoCorrect="off"
          spellCheck={false}
          autoComplete="off"
          enterKeyHint="send"
        />
        <button className="btn" type="submit" disabled={sending || !query.trim()}>
          {sending ? 'Sending…' : 'Invite'}
        </button>
      </form>
      {inviteError ? (
        <p className="field-error" id="invite-error" role="alert">{inviteError}</p>
      ) : (
        <p className="field-hint">Enter a username or pick a friend.</p>
      )}

      {friendMatches.length > 0 && (
        <>
          <div className="suggest-head">Friends</div>
          <ul className="people-list">
            {friendMatches.map((f) => (
              <InviteRow key={f.id} username={f.username} onInvite={() => void invite(f.username)} />
            ))}
          </ul>
        </>
      )}

      {publicMatches.length > 0 && (
        <>
          <div className="suggest-head">Public players</div>
          <ul className="people-list">
            {publicMatches.map((r) => (
              <InviteRow key={r.id} username={r.username} onInvite={() => void invite(r.username)} />
            ))}
          </ul>
        </>
      )}

    </div>
  )
}

function InviteRow({ username, onInvite }: { username: string; onInvite: () => void }) {
  return (
    <li className="person-row">
      <span className="person-tap" style={{ cursor: 'default' }}>
        <span className="avatar">{username.slice(0, 2)}</span>
        <span className="person-main">
          <span className="person-name">{username}</span>
        </span>
      </span>
      <div className="person-actions">
        <button type="button" className="btn-sm primary" onClick={onInvite}>Invite</button>
      </div>
    </li>
  )
}

// ---------- Active ----------

function ActiveView({
  session,
  me,
  act,
  setError,
}: {
  session: GameSession
  me: SessionParticipant
  act: (fn: () => Promise<GameSession | void>) => Promise<boolean>
  setError: (m: string | null) => void
}) {
  const [round, setRound] = useState(session.currentRound)
  useEffect(() => {
    setRound(session.currentRound)
  }, [session.currentRound])

  // Seats this device can fill in: your own, plus every guest when hosting.
  const controlled = session.participants
    .filter((p) => p.status === 'Accepted' && p.canEdit)
    .sort((a, b) => Number(b.isMe) - Number(a.isMe) || a.seat - b.seat)
  const turnId = session.turnParticipantId
  const canFill = (id: string | null) => id != null && controlled.some((p) => p.id === id)
  const [seatId, setSeatId] = useState(canFill(turnId) ? turnId! : me.id)
  // When the turn passes to a player this device fills in, follow it.
  const [followedTurn, setFollowedTurn] = useState(turnId)
  if (followedTurn !== turnId) {
    setFollowedTurn(turnId)
    if (canFill(turnId)) setSeatId(turnId!)
  }
  const seat = controlled.find((p) => p.id === seatId) ?? me
  const target = seat.isMe ? undefined : seat.id

  const opponents = session.participants.filter((p) => p.id !== seat.id && p.status === 'Accepted')

  function payload(n: number) {
    const r = seat.rounds.find((x) => x.roundNumber === n)
    return {
      primaryScore: r?.primaryScore ?? 0,
      primaries: (r?.primaries ?? []).map((s) => ({ name: s.name, score: s.score })),
      turns: (r?.turns ?? []).map((t) => ({ ...t })),
      secondaries: (r?.secondaries ?? []).map((s) => ({ name: s.name, score: s.score })),
    }
  }
  const commit = (n: number, next: ReturnType<typeof payload>) =>
    act(() => setSessionRound(session.id, n, { ...next, participantId: target }))

  const current = payload(round)
  const myRound = seat.rounds.find((r) => r.roundNumber === round)
  const setTurn = (turnOf: string | null, patch: Partial<TurnCp>) => {
    const others = current.turns.filter((t) => t.turnOf !== turnOf)
    const was = current.turns.find((t) => t.turnOf === turnOf) ?? { turnOf, gained: 0, lost: 0 }
    commit(round, { ...current, turns: [...others, { ...was, ...patch }] })
  }
  // The primary score is the sum of its lines whenever there are any.
  const setPrimaries = (primaries: ScoreLine[]) =>
    commit(round, { ...current, primaries, primaryScore: primaries.reduce((sum, p) => sum + p.score, 0) })
  // Lines from the seat's other rounds, offered for one tap.
  const usedPrimaries = [
    ...new Set(seat.rounds.filter((r) => r.roundNumber !== round).flatMap((r) => (r.primaries ?? []).map((p) => p.name))),
  ].filter((n) => !current.primaries.some((p) => p.name === n))
  const addPrimary = (name: string) =>
    // The first line takes any points already entered, so the total stays put.
    setPrimaries([...current.primaries, { name, score: current.primaries.length === 0 ? current.primaryScore : 0 }])

  return (
    <div className="session-body">
      <div className="round-bar">
        <div className="round-chips">
          {Array.from({ length: session.currentRound }, (_, i) => i + 1).map((n) => (
            <button key={n} className={`round-chip ${n === round ? 'active' : ''}`} onClick={() => setRound(n)}>R{n}</button>
          ))}
        </div>
        {session.isHost && (
          <div className="lists-actions">
            {session.currentRound < session.maxRounds ? (
              <button className="btn-sm" onClick={() => act(() => advanceSession(session.id))}>Next round</button>
            ) : (
              <span className="hint final-round-note">Final round</span>
            )}
            <button className="btn-sm primary" onClick={() => act(() => finishSession(session.id))}>
              {session.currentRound < session.maxRounds ? 'End early' : 'Finish'}
            </button>
          </div>
        )}
      </div>

      <GameOptions session={session} act={act} />

      {(session.perPlayerTurns || (session.trackPhases && session.phases.length > 0)) && (
        <PhaseBar session={session} act={act} />
      )}

      <Scoreboard session={session} />

      <div className="session-layout">
        <div className="session-main">
      {controlled.length > 1 && (
        <div className="seat-switcher" role="tablist" aria-label="Player to fill in">
          {controlled.map((p) => (
            <button
              key={p.id}
              type="button"
              role="tab"
              aria-selected={p.id === seat.id}
              className={`seat-chip ${p.id === seat.id ? 'active' : ''}`}
              onClick={() => setSeatId(p.id)}
            >
              {p.isMe ? 'You' : p.username}
              <span className="seat-score">{p.totalScore}</span>
            </button>
          ))}
        </div>
      )}
      <div className="my-panel">
        <h3 className="section-title">{seat.isMe ? `Your round ${round}` : `${seat.username} · round ${round}`}</h3>
        <ScoreSplit p={seat} />
        {round < session.currentRound && (
          <p className="past-round-note">
            Fixing round {round}. Changes here update the totals.{' '}
            <button type="button" className="link-button" onClick={() => setRound(session.currentRound)}>Back to round {session.currentRound}</button>
          </p>
        )}

        <div className="mission-field">
          <span className="cell-label">Mission</span>
          <FactionField
            key={`mission-${seat.id}-${seat.mission ?? ''}`}
            initial={seat.mission ?? ''}
            label={seat.isMe ? 'Your mission' : `${seat.username}'s mission`}
            placeholder="Mission (optional)"
            maxLength={120}
            onSave={(v) => act(() => setSessionMission(session.id, v || null, target))}
          />
        </div>

        <div className="score-cell">
          <span className="cell-label">Primary</span>
          {current.primaries.length === 0 ? (
            <Stepper value={current.primaryScore} min={0} onChange={(v) => commit(round, { ...current, primaryScore: v })} />
          ) : (
            <span className="cell-derived">{current.primaryScore}</span>
          )}
        </div>

        {current.primaries.length > 0 && (
          <ul className="secondary-list" aria-label={`Primary scoring in round ${round}`}>
            {current.primaries.map((s, idx) => (
              <li className="secondary-row" key={idx}>
                <span className="unit-name">{s.name}</span>
                <Stepper
                  value={s.score}
                  min={-MAX_LINE_SCORE}
                  onChange={(v) => setPrimaries(current.primaries.map((x, i) => (i === idx ? { ...x, score: v } : x)))}
                />
                <button className="icon-btn" aria-label={`Remove ${s.name}`} onClick={() => setPrimaries(current.primaries.filter((_, i) => i !== idx))}>×</button>
              </li>
            ))}
          </ul>
        )}
        {current.primaries.length < MAX_SCORE_LINES && (
          <>
            {usedPrimaries.length > 0 && (
              <div className="line-suggestions" aria-label="Primary lines from other rounds">
                {usedPrimaries.map((n) => (
                  <button key={n} type="button" className="btn-sm" onClick={() => addPrimary(n)}>+ {n}</button>
                ))}
              </div>
            )}
            <AddLine
              placeholder={current.primaries.length === 0 ? 'Split primary: add a scoring line…' : 'Add a primary scoring line…'}
              onAdd={addPrimary}
            />
            <p className="line-hint">Lost points? Add a line such as "Lost: unit shot" and step it below 0.</p>
          </>
        )}

        <div className="sub-head">
          <span className="cell-label">Command points</span>
          <span className={`round-total${seat.currentCp < 0 ? ' cp-negative' : ''}`}>CP now: <b>{seat.currentCp}</b></span>
        </div>
        {seat.currentCp < 0 && (
          <p className="cp-warning" role="status">
            CP is below 0. Check the CP gained below, or remove a stratagem logged by mistake.
          </p>
        )}
        <ul className="cp-turns" aria-label={`CP in round ${round}`}>
          {cpRows(session, current.turns).map((t) => {
            const now = round === session.currentRound && t.turnOf != null && t.turnOf === session.turnParticipantId
            return (
              <li key={t.turnOf ?? 'round'} className={`cp-turn${now ? ' now' : ''}`}>
                <span className="cell-label">{turnLabel(session, t.turnOf, seat)}</span>
                <span className="cp-pair">
                  <span className="cp-tag">CP gained</span>
                  <Stepper value={t.gained} onChange={(v) => setTurn(t.turnOf, { gained: v })} />
                </span>
                <span className="cp-pair">
                  <span className="cp-tag">CP lost</span>
                  <Stepper value={t.lost} onChange={(v) => setTurn(t.turnOf, { lost: v })} />
                </span>
              </li>
            )
          })}
        </ul>

        <ActionPanel key={`actions-${seat.id}`} session={session} me={seat} round={round} act={act} setError={setError} />

        <div className="sub-head">
          <span className="cell-label">Secondaries</span>
          <span className="round-total">Round total: {myRound?.roundTotal ?? 0}</span>
        </div>
        <ul className="secondary-list">
          {current.secondaries.map((s, idx) => (
            <li className="secondary-row" key={idx}>
              <span className="unit-name">{s.name}</span>
              <Stepper
                value={s.score}
                min={0}
                onChange={(v) => {
                  const next = { ...current, secondaries: current.secondaries.map((x, i) => (i === idx ? { ...x, score: v } : x)) }
                  commit(round, next)
                }}
              />
              <button className="icon-btn" aria-label="Remove" onClick={() => commit(round, { ...current, secondaries: current.secondaries.filter((_, i) => i !== idx) })}>×</button>
            </li>
          ))}
        </ul>
        {current.secondaries.length < MAX_SCORE_LINES && (
          <AddLine
            placeholder="Add a secondary…"
            onAdd={(name) => commit(round, { ...current, secondaries: [...current.secondaries, { name, score: 0 }] })}
          />
        )}

        {(round >= session.maxRounds || (seat.bonuses ?? []).length > 0) && (
          <BonusLines session={session} seat={seat} act={act} />
        )}

        <UnitTracker key={`units-${seat.id}`} session={session} me={seat} act={act} />
      </div>
        </div>

        {opponents.length > 0 && (
          <aside className="session-aside">
            <div>
              <h3 className="section-title">Opponents</h3>
              <div className="opponent-cards">
                {opponents.map((o) => <OpponentCard key={o.id} p={o} />)}
              </div>
            </div>
          </aside>
        )}
      </div>

      <div className="create-actions">
        <button className="btn" onClick={() => act(() => leaveSession(session.id).then(() => undefined))}>Leave game</button>
      </div>
    </div>
  )
}

// One CP row per turn of the round in turn order, or a single row when players
// don't take turns, plus any saved turn not otherwise shown.
function cpRows(session: GameSession, saved: TurnCp[]): TurnCp[] {
  const keys: (string | null)[] = session.perPlayerTurns ? [...session.turnOrder] : [null]
  for (const t of saved) if (!keys.includes(t.turnOf)) keys.push(t.turnOf)
  return keys.map((k) => saved.find((t) => t.turnOf === k) ?? { turnOf: k, gained: 0, lost: 0 })
}

// "Your turn" only on your own seat, so a guest's seat names whose turn it was.
function turnLabel(session: GameSession, turnOf: string | null, seat: SessionParticipant): string {
  if (turnOf == null) return session.perPlayerTurns ? 'Whole round' : 'This round'
  const p = session.participants.find((x) => x.id === turnOf)
  if (!p) return 'Former player'
  return p.isMe && seat.isMe ? 'Your turn' : `${p.username}'s turn`
}

// A seat's game total split into primary, secondary and bonus points.
function ScoreSplit({ p }: { p: SessionParticipant }) {
  const primary = p.rounds.reduce((sum, r) => sum + r.primaryScore, 0)
  const secondary = p.rounds.reduce((sum, r) => sum + r.secondaryTotal, 0)
  const bonus = (p.bonuses ?? []).reduce((sum, x) => sum + x.score, 0)
  return (
    <p className="game-split">
      Game: <b>{p.totalScore}</b> · primary {primary} · secondary {secondary}
      {bonus !== 0 && <> · bonus {bonus}</>}
    </p>
  )
}

// Points outside the rounds, such as end-of-game bonuses. Lines may go below 0 for penalties.
function BonusLines({
  session,
  seat,
  act,
}: {
  session: GameSession
  seat: SessionParticipant
  act: (fn: () => Promise<GameSession | void>) => Promise<boolean>
}) {
  const lines = seat.bonuses ?? []
  const save = (next: ScoreLine[]) => act(() => setSessionBonuses(session.id, next, seat.isMe ? undefined : seat.id))
  return (
    <>
      <div className="sub-head">
        <span className="cell-label">Game bonus</span>
        <span className="round-total">Outside the rounds</span>
      </div>
      {lines.length > 0 && (
        <ul className="secondary-list" aria-label="Game bonus points">
          {lines.map((s, idx) => (
            <li className="secondary-row" key={idx}>
              <span className="unit-name">{s.name}</span>
              <Stepper
                value={s.score}
                min={-MAX_LINE_SCORE}
                onChange={(v) => save(lines.map((x, i) => (i === idx ? { ...x, score: v } : x)))}
              />
              <button className="icon-btn" aria-label={`Remove ${s.name}`} onClick={() => save(lines.filter((_, i) => i !== idx))}>×</button>
            </li>
          ))}
        </ul>
      )}
      {lines.length < MAX_SCORE_LINES && (
        <AddLine placeholder="Add bonus points, such as a painted army…" onAdd={(name) => save([...lines, { name, score: 0 }])} />
      )}
    </>
  )
}

// Who goes first, and whether phases are tracked. The host changes them at any
// time, e.g. for a new roll-off each round; everyone else sees who goes first.
function GameOptions({
  session,
  act,
}: {
  session: GameSession
  act: (fn: () => Promise<GameSession | void>) => Promise<boolean>
}) {
  const seats = session.participants
    .filter((p) => p.status === 'Accepted')
    .sort((a, b) => a.seat - b.seat)
  const first = seats.find((p) => p.id === session.firstParticipantId) ?? null
  // Who goes first is picked by the host during setup and fixed from the start.
  const picking = session.isHost && session.status === 'Setup' && seats.length >= 2
  const canPhase = session.isHost && session.phases.length > 0
  const note = first
    ? first.isMe ? 'You go first' : `${first.username} goes first`
    : session.status === 'Setup' && seats.length >= 2 ? 'The host picks who goes first' : null
  if (!picking && !canPhase && !note) return null
  return (
    <div className="game-options">
      {picking ? (
        <div className="first-picker" role="radiogroup" aria-label="Goes first">
          <span className="cell-label">Goes first</span>
          <div className="first-chips">
            {seats.map((p) => (
              <button
                key={p.id}
                type="button"
                role="radio"
                aria-checked={p.id === first?.id}
                className={`seat-chip ${p.id === first?.id ? 'active' : ''}`}
                onClick={() => {
                  if (p.id !== first?.id) void act(() => setSessionOptions(session.id, { firstParticipantId: p.id }))
                }}
              >
                {p.isMe ? 'You' : p.username}
              </button>
            ))}
          </div>
        </div>
      ) : (
        note && <p className="game-first-note">{note}</p>
      )}
      {canPhase && (
        <label className="game-check">
          <input
            type="checkbox"
            checked={session.trackPhases}
            onChange={(e) => void act(() => setSessionOptions(session.id, { trackPhases: e.target.checked }))}
          />
          Track phases
        </label>
      )}
    </div>
  )
}

// Where the round is: whose turn and, when tracked, which phase. The host steps
// through it; at the round's end the forward button starts the next round.
function PhaseBar({
  session,
  act,
}: {
  session: GameSession
  act: (fn: () => Promise<GameSession | void>) => Promise<boolean>
}) {
  const order = session.turnOrder
  const turnIndex = order.findIndex((id) => id === session.turnParticipantId)
  const turnPlayer = session.participants.find((p) => p.id === session.turnParticipantId) ?? null
  const phases = session.trackPhases ? session.phases : []
  const lastPhase = session.currentPhase >= phases.length - 1
  const lastTurn = !session.perPlayerTurns || turnIndex >= order.length - 1
  const isFirst = (phases.length === 0 || session.currentPhase === 0) && (!session.perPlayerTurns || turnIndex <= 0)
  const isLast = lastPhase && lastTurn
  const finalRound = session.currentRound >= session.maxRounds
  const phase = phases[session.currentPhase] ?? phases[0]

  return (
    <div className="phase-bar">
      <div className="phase-now" aria-live="polite">
        {turnPlayer && <span className="phase-turn">{turnPlayer.isMe ? 'Your turn' : `${turnPlayer.username}'s turn`}</span>}
        {phase && <span className="phase-name">{phase} phase</span>}
      </div>
      {phases.length > 0 && <ol className="phase-steps">
        {phases.map((p, i) => (
          <li
            key={p}
            className={i === session.currentPhase ? 'active' : i < session.currentPhase ? 'done' : ''}
            aria-current={i === session.currentPhase ? 'step' : undefined}
          >
            {p}
          </li>
        ))}
      </ol>}
      {session.isHost && (
        <div className="phase-nav">
          <button className="btn-sm" disabled={isFirst} onClick={() => act(() => stepSession(session.id, false))}>
            Back
          </button>
          {!isLast ? (
            <button className="btn-sm primary" onClick={() => act(() => stepSession(session.id, true))}>
              {phases.length === 0 ? 'Next turn' : lastPhase && session.perPlayerTurns ? 'Next player' : 'Next phase'}
            </button>
          ) : finalRound ? (
            <span className="hint final-round-note">End of the final round</span>
          ) : (
            <button className="btn-sm primary" onClick={() => act(() => advanceSession(session.id))}>
              Next round
            </button>
          )}
        </div>
      )}
    </div>
  )
}

function Scoreboard({ session }: { session: GameSession }) {
  const players = [...session.participants.filter((p) => p.status === 'Accepted')].sort((a, b) => b.totalScore - a.totalScore)
  return (
    <ul className="scoreboard">
      {players.map((p) => (
        <li className="score-row" key={p.id}>
          <span className="score-name">{p.username}{p.isMe ? ' (you)' : ''}</span>
          <span className="score-bits">
            <b>{p.totalScore}</b> vp · <span className={p.currentCp < 0 ? 'cp-negative' : undefined}>{p.currentCp} cp</span> · {p.unitsDestroyed}/{p.unitsTotal} lost
          </span>
        </li>
      ))}
    </ul>
  )
}

// The seat's detachments; tapping one with rules shows them.
function DetachmentList({ session, seat }: { session: GameSession; seat: SessionParticipant }) {
  const label = useGameSystem(session.gameSystemKey).detachmentLabel
  const [open, setOpen] = useState<number | null>(null)
  const detachments = seat.detachments ?? []
  if (detachments.length === 0) return null
  return (
    <ul className="unit-list det-list">
      {detachments.map((d, i) => {
        const shown = !!d.rules && open === i
        const top = (
          <span className="unit-top">
            <span className="u-det-label">{label}</span>
            <span className="unit-name">{d.name || label}</span>
            {d.points != null && d.points > 0 && <span className="u-pts">{d.points}</span>}
            {d.rules && <span className="u-sheet" aria-hidden="true">{shown ? '▴' : '▾'}</span>}
          </span>
        )
        return (
          <li className={`unit-row det-row${shown ? ' open' : ''}`} key={i}>
            {d.rules ? (
              <button type="button" className="unit-main" aria-expanded={shown} onClick={() => setOpen(shown ? null : i)}>
                {top}
              </button>
            ) : (
              <div className="unit-main">{top}</div>
            )}
            {shown && <p className="u-enh-text">{d.rules}</p>}
          </li>
        )
      })}
    </ul>
  )
}

function UnitTracker({
  session,
  me,
  act,
}: {
  session: GameSession
  me: SessionParticipant
  act: (fn: () => Promise<GameSession | void>) => Promise<boolean>
}) {
  // Edit mode swaps the play controls for remove buttons, to fix typed-in mistakes.
  const [editing, setEditing] = useState(false)
  // Collapsing the list keeps a long army from burying the rest of the screen; remembered per device.
  const [shown, setShown] = useState(() => localStorage.getItem(UNITS_SHOWN_KEY) !== 'false')
  const toggleShown = () =>
    setShown((v) => {
      localStorage.setItem(UNITS_SHOWN_KEY, String(!v))
      return !v
    })
  // Units whose datasheet is expanded.
  const [openIds, setOpenIds] = useState<ReadonlySet<string>>(new Set())
  const toggle = (id: string) =>
    setOpenIds((prev) => {
      const next = new Set(prev)
      if (!next.delete(id)) next.add(id)
      return next
    })
  const target = me.isMe ? undefined : me.id
  // The unit whose status picker is open, and statuses offered: the defaults plus any used in this game.
  const [statusId, setStatusId] = useState<string | null>(null)
  const suggestions = uniqueStatuses([
    ...DEFAULT_STATUSES,
    ...session.participants.flatMap((p) => p.units.flatMap((u) => u.statuses ?? [])),
  ])
  return (
    <>
      <div className="sub-head">
        <button type="button" className="units-toggle" aria-expanded={shown} onClick={toggleShown}>
          <span className="cell-label">{me.isMe ? 'Your units' : `${me.username}'s units`}</span>
          {me.units.length > 0 && <span className="round-total">{me.unitsDestroyed} of {me.unitsTotal} lost</span>}
          <span aria-hidden="true">{shown ? '▴' : '▾'}</span>
        </button>
        {shown && me.units.length > 0 && (
          <button type="button" className="btn-sm ghost" aria-pressed={editing} onClick={() => setEditing((v) => !v)}>
            {editing ? 'Done' : 'Edit'}
          </button>
        )}
      </div>
      {shown && (
      <div className="unit-group">
          <DetachmentList session={session} seat={me} />
          {me.units.length === 0 && <p className="empty-note left">No units yet. Add them as they hit the table.</p>}
          <ul className="unit-list">
            {orderUnits(me.units).map(({ unit: u, attached }) => {
              // Tapping a unit shows its enhancement text and datasheet, when it has either.
              const enhTexts = (u.enhancements ?? []).filter((x) => x.text)
              const hasDetail = u.datasheet !== null || enhTexts.length > 0
              const open = hasDetail && openIds.has(u.id)
              const summary = (
                <>
                  <span className="unit-top">
                    <span className="unit-name">{u.name}</span>
                    {u.isWarlord && <span className="u-warlord" title="Warlord">★</span>}
                    {u.points > 0 && <span className="u-pts">{u.points}</span>}
                    {hasDetail && <span className="u-sheet" aria-hidden="true">{open ? '▴' : '▾'}</span>}
                  </span>
                  {(u.enhancementName || u.wargear.length > 0) && (
                    <span className="unit-sub">
                      {u.enhancementName && <span className="u-enh">{u.enhancementName}</span>}
                      {u.wargear.length > 0 && <span className="u-wargear">{u.wargear.join(', ')}</span>}
                    </span>
                  )}
                  {(u.statuses ?? []).length > 0 && (
                    <span className="u-statuses">
                      {u.statuses.map((s) => (
                        <span key={s.name} className={`u-status${s.clears ? ' clears' : ''}`}>{s.name}</span>
                      ))}
                    </span>
                  )}
                </>
              )
              return (
              <li className={`unit-row${u.destroyed ? ' dead' : ''}${open ? ' open' : ''}${attached ? ' attached' : ''}`} key={u.id}>
                {hasDetail ? (
                  <button type="button" className="unit-main" aria-expanded={open} onClick={() => toggle(u.id)}>
                    {summary}
                  </button>
                ) : (
                  <div className="unit-main">{summary}</div>
                )}
                {!editing && !u.destroyed && (
                  <button
                    type="button"
                    className="btn-sm ghost status-btn"
                    aria-expanded={statusId === u.id}
                    aria-label={`Statuses for ${u.name}`}
                    onClick={() => setStatusId((v) => (v === u.id ? null : u.id))}
                  >
                    {statusId === u.id ? 'Done' : 'Status'}
                  </button>
                )}
                {editing ? (
                  <div className="unit-controls">
                    {u.startingModels === 1 && (
                      <WoundsField
                        key={`w-${u.wounds ?? ''}`}
                        unit={u}
                        onSave={(w) => act(() => updateSessionUnit(session.id, u.id, { wounds: w }))}
                      />
                    )}
                    <button
                      type="button"
                      className="btn-sm danger"
                      onClick={() => {
                        if (window.confirm(`Remove ${u.name} from the game?`)) void act(() => removeSessionUnit(session.id, u.id))
                      }}
                    >
                      Remove
                    </button>
                  </div>
                ) : (
                  <div className="unit-controls">
                    {u.wounds != null ? (
                      <Stepper
                        value={u.woundsLeft ?? 0}
                        min={0}
                        max={u.wounds}
                        suffix={`/ ${u.wounds} W`}
                        label="wounds"
                        onChange={(v) => act(() => updateSessionUnit(session.id, u.id, { woundsLeft: v }))}
                      />
                    ) : (
                      <Stepper
                        value={u.currentModels}
                        min={0}
                        max={u.startingModels}
                        suffix={`/ ${u.startingModels}`}
                        onChange={(v) => act(() => updateSessionUnit(session.id, u.id, { currentModels: v }))}
                      />
                    )}
                    <button
                      className={`btn-sm ${u.destroyed ? 'danger' : 'ghost'}`}
                      onClick={() => act(() => updateSessionUnit(session.id, u.id, { destroyed: !u.destroyed }))}
                    >
                      {u.destroyed ? 'Dead' : 'Kill'}
                    </button>
                  </div>
                )}
                {editing && (
                  <AttachSelect
                    units={me.units}
                    unit={u}
                    onChange={(to) => act(() => attachSessionUnit(session.id, u.id, to))}
                  />
                )}
                {!editing && !u.destroyed && statusId === u.id && (
                  <StatusPicker
                    unit={u}
                    suggestions={suggestions}
                    onSave={(statuses) => act(() => updateSessionUnit(session.id, u.id, { statuses }))}
                  />
                )}
                {open && enhTexts.map((x, i) => (
                  <p className="u-enh-text" key={i}>
                    <b>{x.name}:</b> {x.text}
                  </p>
                ))}
                {open && u.datasheet && <DatasheetView sheet={u.datasheet} systemKey={session.gameSystemKey} />}
              </li>
              )
            })}
          </ul>
          <AddUnitForm
            targets={attachTargets(me.units, null)}
            onAdd={(unit) => act(() => addSessionUnit(session.id, { ...unit, participantId: target }))}
          />
      </div>
      )}
    </>
  )
}

const UNITS_SHOWN_KEY = 'bl.liveUnitsShown'

// Units in order, each bodyguard followed by the leaders attached to it.
function orderUnits(units: SessionUnit[]): { unit: SessionUnit; attached: boolean }[] {
  const ids = new Set(units.map((u) => u.id))
  return units
    .filter((u) => !u.attachedToUnitId || !ids.has(u.attachedToUnitId))
    .flatMap((top) => [
      { unit: top, attached: false },
      ...units.filter((u) => u.attachedToUnitId === top.id).map((u) => ({ unit: u, attached: true })),
    ])
}

// Units another can attach to: standalone ones. None when the unit already leads others (null for a new unit).
function attachTargets(units: SessionUnit[], unit: SessionUnit | null): SessionUnit[] {
  if (unit && units.some((x) => x.attachedToUnitId === unit.id)) return []
  return units.filter((t) => t.id !== unit?.id && !t.attachedToUnitId)
}

// The bodyguard a leader is attached to; the two count as one unit.
function AttachSelect({
  units,
  unit,
  onChange,
}: {
  units: SessionUnit[]
  unit: SessionUnit
  onChange: (targetUnitId: string | null) => void
}) {
  const targets = attachTargets(units, unit)
  if (targets.length === 0) return null
  return (
    <label className="attach-field">
      <span className="cp-tag">Attached to</span>
      <select
        className="search-box"
        aria-label={`Unit ${unit.name} is attached to`}
        value={unit.attachedToUnitId ?? ''}
        onChange={(e) => onChange(e.target.value || null)}
      >
        <option value="">Not attached</option>
        {targets.map((t) => (
          <option key={t.id} value={t.id}>{t.name}</option>
        ))}
      </select>
    </label>
  )
}

// The server keeps this many statuses per unit.
const MAX_STATUSES = 6
const DEFAULT_STATUSES: UnitStatus[] = [
  { name: 'Battle-shocked', clears: true },
  { name: 'In reserves', clears: false },
  { name: 'Embarked', clears: false },
]

// First of each name, ignoring case.
function uniqueStatuses(list: UnitStatus[]): UnitStatus[] {
  const seen = new Set<string>()
  return list.filter((s) => {
    const key = s.name.toLowerCase()
    if (seen.has(key)) return false
    seen.add(key)
    return true
  })
}

// Toggles a unit's statuses: offered ones in one tap, or a new one typed in.
function StatusPicker({
  unit,
  suggestions,
  onSave,
}: {
  unit: SessionUnit
  suggestions: UnitStatus[]
  onSave: (statuses: UnitStatus[]) => Promise<boolean>
}) {
  const [name, setName] = useState('')
  const [clears, setClears] = useState(false)
  const current = unit.statuses ?? []
  const has = (n: string) => current.some((s) => s.name.toLowerCase() === n.toLowerCase())
  const full = current.length >= MAX_STATUSES
  const toggle = (s: UnitStatus) =>
    onSave(has(s.name) ? current.filter((x) => x.name.toLowerCase() !== s.name.toLowerCase()) : [...current, s])
  return (
    <div className="status-picker">
      <div className="line-suggestions" role="group" aria-label={`Statuses for ${unit.name}`}>
        {uniqueStatuses([...current, ...suggestions]).map((s) => (
          <button
            key={s.name}
            type="button"
            className={`status-chip${has(s.name) ? ' on' : ''}`}
            aria-pressed={has(s.name)}
            disabled={!has(s.name) && full}
            onClick={() => void toggle(s)}
          >
            {s.name}{s.clears ? ' ↻' : ''}
          </button>
        ))}
      </div>
      <form
        className="status-add"
        onSubmit={(e) => {
          e.preventDefault()
          const n = name.trim()
          if (!n || full || has(n)) return
          void onSave([...current, { name: n, clears }]).then((ok) => {
            if (ok) {
              setName('')
              setClears(false)
            }
          })
        }}
      >
        <input
          className="search-box"
          placeholder="New status, e.g. Condemned"
          aria-label="New status"
          value={name}
          maxLength={30}
          onChange={(e) => setName(e.target.value)}
        />
        <button className="btn-sm" type="submit" disabled={!name.trim() || full}>Add</button>
        <label className="game-check status-clears">
          <input type="checkbox" checked={clears} onChange={(e) => setClears(e.target.checked)} />
          Clears at this player's next turn
        </label>
      </form>
      <p className="line-hint">↻ clears when this player's next turn starts.</p>
    </div>
  )
}

// Uses logged in the round on screen; new ones go in the current round.
function ActionPanel({
  session,
  me,
  round,
  act,
  setError,
}: {
  session: GameSession
  me: SessionParticipant
  round: number
  act: (fn: () => Promise<GameSession | void>) => Promise<boolean>
  setError: (m: string | null) => void
}) {
  const shown = me.actions.filter((a) => a.roundNumber === round)
  const [kind, setKind] = useState<ActionKind>('Stratagem')
  const [name, setName] = useState('')
  const [cp, setCp] = useState('')

  function add() {
    const n = name.trim()
    if (!n) return
    const cpCost = cp.trim() === '' ? null : Number(cp)
    act(() =>
      logSessionAction(session.id, {
        roundNumber: session.currentRound,
        kind,
        name: n,
        cpCost: Number.isNaN(cpCost as number) ? null : cpCost,
        note: null,
        participantId: me.isMe ? undefined : me.id,
      }),
    ).then(() => {
      setName('')
      setCp('')
    })
    setError(null)
  }

  return (
    <>
      <div className="sub-head"><span className="cell-label">Abilities & stratagems, round {round}</span></div>
      {shown.length > 0 && (
        <ul className="action-list">
          {shown.map((a) => (
            <li className="action-row" key={a.id}>
              <span className={`kind-tag ${a.kind.toLowerCase()}`}>{a.kind === 'Stratagem' ? 'STR' : 'ABL'}</span>
              <span className="action-main">
                <span className="unit-name">{a.name}</span>
                <span className="person-sub">
                  R{a.roundNumber}{a.turnOf ? ` · ${turnLabel(session, a.turnOf, me)}` : ''}{a.phase ? ` · ${a.phase}` : ''}
                  {a.cpCost != null ? ` · ${a.cpCost} CP${a.refunded ? ' refunded' : ''}` : ''}
                </span>
              </span>
              {(a.cpCost ?? 0) > 0 && (
                <button
                  type="button"
                  className={`btn-sm refund-btn${a.refunded ? ' on' : ' ghost'}`}
                  aria-pressed={a.refunded}
                  title="Give the CP back, e.g. when an ability refunds it"
                  onClick={() => act(() => setActionRefunded(session.id, a.id, !a.refunded))}
                >
                  {a.refunded ? 'Refunded' : 'Refund'}
                </button>
              )}
              <button className="icon-btn" aria-label="Remove" onClick={() => act(() => deleteSessionAction(session.id, a.id))}>×</button>
            </li>
          ))}
        </ul>
      )}
      {round !== session.currentRound && shown.length === 0 && <p className="line-hint">None logged in round {round}.</p>}
      {round === session.currentRound && (
      <div className="action-add">
        <div className="segmented sm">
          <button className={kind === 'Stratagem' ? 'active' : ''} onClick={() => setKind('Stratagem')}>Stratagem</button>
          <button className={kind === 'Ability' ? 'active' : ''} onClick={() => setKind('Ability')}>Ability</button>
        </div>
        <div className="action-inputs">
          <input className="search-box" placeholder={kind === 'Stratagem' ? 'Stratagem name…' : 'Ability name…'} value={name} onChange={(e) => setName(e.target.value)} />
          <input className="cp-input" inputMode="numeric" placeholder="CP" value={cp} onChange={(e) => setCp(e.target.value.replace(/[^0-9]/g, ''))} />
          <button className="btn-sm primary" onClick={add}>Log</button>
        </div>
      </div>
      )}
    </>
  )
}

function OpponentCard({ p }: { p: SessionParticipant }) {
  return (
    <div className="opponent-card">
      <div className="opp-head">
        <span className="person-name">{p.username}</span>
        <span className="person-sub">{p.factionName ?? '-'}</span>
      </div>
      {p.mission && <div className="opp-mission">Mission: {p.mission}</div>}
      <div className="opp-stats">
        <span><b>{p.totalScore}</b> vp</span>
        <span><b>{p.currentCp}</b> cp</span>
        <span><b>{p.unitsDestroyed}/{p.unitsTotal}</b> lost</span>
      </div>
      <ScoreSplit p={p} />
      {p.rounds.length > 0 && (
        <div className="opp-rounds">
          {p.rounds.map((r) => (
            <span key={r.roundNumber} className="opp-round">R{r.roundNumber}: {r.roundTotal}</span>
          ))}
        </div>
      )}
      {p.actions.length > 0 && (
        <div className="opp-actions">{p.actions.length} ability/stratagem use{p.actions.length === 1 ? '' : 's'}</div>
      )}
    </div>
  )
}

// ---------- Finished ----------

function FinishedView({ session }: { session: GameSession }) {
  const players = [...session.participants.filter((p) => p.status === 'Accepted')].sort((a, b) => b.totalScore - a.totalScore)
  const best = players[0]?.totalScore ?? 0
  return (
    <div className="session-body session-finished">
      <h3 className="section-title">{session.status === 'Abandoned' ? 'Game abandoned' : 'Final standings'}</h3>
      <ol className="standings">
        {players.map((p) => (
          <li key={p.id} className={`standing-row ${p.totalScore === best ? 'winner' : ''}`}>
            <span className="score-name">{p.username}{p.isMe ? ' (you)' : ''}</span>
            <span className="score-bits"><b>{p.totalScore}</b> vp · {p.factionName ?? '-'}</span>
          </li>
        ))}
      </ol>

      {players.some((p) => p.rounds.length > 0) && (
        <div className="final-breakdown">
          {players.map((p) => (
            <div className="fb-player" key={p.id}>
              <div className="fb-head">
                <span className="person-name">{p.username}{p.isMe ? ' (you)' : ''}</span>
                <span className="person-sub">{p.unitsDestroyed}/{p.unitsTotal} units lost</span>
              </div>
              <ScoreSplit p={p} />
              {p.rounds.length > 0 && (
                <div className="opp-rounds">
                  {p.rounds.map((r) => (
                    <span className="opp-round" key={r.roundNumber}>R{r.roundNumber}: {r.roundTotal}</span>
                  ))}
                </div>
              )}
            </div>
          ))}
        </div>
      )}

      <p className="empty-note">
        {players.some((p) => p.isGuest)
          ? "This game has been recorded in each registered player's history."
          : "This game has been recorded in each player's history."}
      </p>
    </div>
  )
}

// ---------- shared ----------

function Stepper({
  value,
  onChange,
  min = 0,
  max,
  suffix,
  label,
}: {
  value: number
  onChange: (v: number) => void
  min?: number
  max?: number
  suffix?: string
  // Names what is counted, for screen readers ("Decrease wounds").
  label?: string
}) {
  const dec = () => onChange(Math.max(min, value - 1))
  const inc = () => onChange(max != null ? Math.min(max, value + 1) : value + 1)
  return (
    <span className="stepper">
      <button className="step-btn" aria-label={label ? `Decrease ${label}` : 'Decrease'} onClick={dec} disabled={value <= min}>−</button>
      <span className={`step-value${value < 0 ? ' negative' : ''}`}>{value}{suffix ? ` ${suffix}` : ''}</span>
      <button className="step-btn" aria-label={label ? `Increase ${label}` : 'Increase'} onClick={inc} disabled={max != null && value >= max}>+</button>
    </span>
  )
}

// Saves on blur or Enter, only when the value changed.
function FactionField({
  initial,
  label,
  onSave,
  placeholder = 'Faction (optional)',
  maxLength = 200,
}: {
  initial: string
  label: string
  onSave: (value: string) => void
  placeholder?: string
  maxLength?: number
}) {
  const [value, setValue] = useState(initial)
  const save = () => {
    if (value.trim() !== initial.trim()) onSave(value.trim())
  }
  return (
    <input
      className="search-box faction-input"
      placeholder={placeholder}
      aria-label={label}
      value={value}
      maxLength={maxLength}
      onChange={(e) => setValue(e.target.value)}
      onBlur={save}
      onKeyDown={(e) => {
        if (e.key === 'Enter') e.currentTarget.blur()
      }}
      enterKeyHint="done"
    />
  )
}

// A unit typed in at the table: name, models, and optional points and wounds.
function AddUnitForm({
  targets,
  onAdd,
}: {
  // Units a new leader can be attached to.
  targets: SessionUnit[]
  onAdd: (unit: {
    name: string
    models: number | null
    points: number | null
    wounds: number | null
    attachedToUnitId: string | null
  }) => Promise<boolean>
}) {
  const [name, setName] = useState('')
  const [attachTo, setAttachTo] = useState('')
  const [models, setModels] = useState('')
  const [points, setPoints] = useState('')
  const [wounds, setWounds] = useState('')
  const toNum = (s: string) => (s.trim() === '' ? null : Number(s))
  // Wounds are counted for single-model units only.
  const single = (toNum(models) ?? 1) === 1
  return (
    <form
      className="action-inputs add-unit"
      onSubmit={(e) => {
        e.preventDefault()
        const n = name.trim()
        if (!n) return
        const w = single ? toNum(wounds) : null
        const to = targets.some((t) => t.id === attachTo) ? attachTo : null
        void onAdd({ name: n, models: toNum(models), points: toNum(points), wounds: w && w > 0 ? w : null, attachedToUnitId: to }).then((ok) => {
          if (ok) {
            setName('')
            setModels('')
            setPoints('')
            setWounds('')
            setAttachTo('')
          }
        })
      }}
    >
      <input className="search-box" placeholder="Unit name" aria-label="Unit name" value={name} maxLength={100} onChange={(e) => setName(e.target.value)} />
      <input className="cp-input" inputMode="numeric" placeholder="Size" aria-label="Models" value={models} onChange={(e) => setModels(e.target.value.replace(/[^0-9]/g, ''))} />
      <input className="cp-input" inputMode="numeric" placeholder="Pts" aria-label="Points" value={points} onChange={(e) => setPoints(e.target.value.replace(/[^0-9]/g, ''))} />
      <input
        className="cp-input"
        inputMode="numeric"
        placeholder="W"
        aria-label="Wounds (single-model units)"
        title="Wounds, to count damage on a single-model unit"
        value={single ? wounds : ''}
        disabled={!single}
        onChange={(e) => setWounds(e.target.value.replace(/[^0-9]/g, ''))}
      />
      <button className="btn-sm primary" type="submit" disabled={!name.trim()}>Add</button>
      {targets.length > 0 && (
        <label className="attach-field">
          <span className="cp-tag">Attached to</span>
          <select className="search-box" aria-label="New unit is attached to" value={attachTo} onChange={(e) => setAttachTo(e.target.value)}>
            <option value="">Not attached</option>
            {targets.map((t) => (
              <option key={t.id} value={t.id}>{t.name}</option>
            ))}
          </select>
        </label>
      )}
    </form>
  )
}

// A single-model unit's wounds; empty stops counting them. Saves on blur or Enter.
function WoundsField({ unit, onSave }: { unit: SessionUnit; onSave: (wounds: number) => void }) {
  const initial = unit.wounds != null ? String(unit.wounds) : ''
  const [value, setValue] = useState(initial)
  return (
    <input
      className="cp-input"
      inputMode="numeric"
      placeholder="W"
      aria-label={`Wounds for ${unit.name}`}
      title="Wounds, to count damage on this model"
      value={value}
      onChange={(e) => setValue(e.target.value.replace(/[^0-9]/g, ''))}
      onBlur={() => {
        if (value !== initial) onSave(value === '' ? 0 : Number(value))
      }}
      onKeyDown={(e) => {
        if (e.key === 'Enter') e.currentTarget.blur()
      }}
      enterKeyHint="done"
    />
  )
}

// The server keeps this many primary lines and secondaries per round.
const MAX_SCORE_LINES = 8
const MAX_LINE_SCORE = 999

function AddLine({ placeholder, onAdd }: { placeholder: string; onAdd: (name: string) => void }) {
  const [name, setName] = useState('')
  return (
    <form
      className="invite-row"
      onSubmit={(e) => {
        e.preventDefault()
        const n = name.trim()
        if (n) {
          onAdd(n)
          setName('')
        }
      }}
    >
      <input className="search-box" placeholder={placeholder} aria-label={placeholder.replace('…', '')} value={name} onChange={(e) => setName(e.target.value)} maxLength={80} />
      <button className="btn" type="submit">Add</button>
    </form>
  )
}
