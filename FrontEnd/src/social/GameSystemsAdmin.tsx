import { useState } from 'react'
import { createGameSystem, deleteGameSystem, updateGameSystem } from '../lib/admin'
import { splitKeywords } from '../lib/datasheet'
import { loadGameSystems, OTHER_SYSTEM, useGameSystems, type GameSystem } from '../lib/gameSystems'

// Text-field copy of a game system while it is edited.
interface Draft {
  key: string
  name: string
  sortOrder: string
  unitStats: string
  weaponTypes: { name: string; columns: string }[]
  phases: string
  perPlayerTurns: boolean
  rounds: string
  usesPoints: boolean
  battleSizes: { name: string; points: string }[]
  unitLabel: string
  unitsLabel: string
  enhancementLabel: string
  enhancementsLabel: string
  detachmentLabel: string
}

const NEW = '\u0000new'

function draftOf(s: GameSystem | null, nextOrder: number): Draft {
  return {
    key: s?.key ?? '',
    name: s?.name ?? '',
    sortOrder: String(s?.sortOrder ?? nextOrder),
    unitStats: (s?.unitStats ?? []).join(', '),
    weaponTypes: (s?.weaponTypes ?? [{ name: 'Ranged', columns: [] }, { name: 'Melee', columns: [] }]).map((w) => ({
      name: w.name,
      columns: w.columns.join(', '),
    })),
    phases: (s?.phases ?? []).join(', '),
    perPlayerTurns: s?.perPlayerTurns ?? false,
    rounds: String(s?.rounds ?? 5),
    usesPoints: s?.usesPoints ?? true,
    battleSizes: (s?.battleSizes ?? []).map((b) => ({ name: b.name, points: String(b.points) })),
    unitLabel: s?.unitLabel ?? 'Unit',
    unitsLabel: s?.unitsLabel ?? 'Units',
    enhancementLabel: s?.enhancementLabel ?? 'Enhancement',
    enhancementsLabel: s?.enhancementsLabel ?? 'Enhancements',
    detachmentLabel: s?.detachmentLabel ?? 'Detachment',
  }
}

function systemOf(d: Draft): GameSystem {
  return {
    key: d.key,
    name: d.name.trim(),
    sortOrder: parseInt(d.sortOrder, 10) || 0,
    unitStats: splitKeywords(d.unitStats),
    weaponTypes: d.weaponTypes
      .filter((w) => w.name.trim())
      .map((w) => ({ name: w.name.trim(), columns: splitKeywords(w.columns) })),
    phases: splitKeywords(d.phases),
    perPlayerTurns: d.perPlayerTurns,
    rounds: parseInt(d.rounds, 10) || 0,
    usesPoints: d.usesPoints,
    battleSizes: d.usesPoints
      ? d.battleSizes.filter((b) => b.name.trim()).map((b) => ({ name: b.name.trim(), points: parseInt(b.points, 10) || 0 }))
      : [],
    unitLabel: d.unitLabel,
    unitsLabel: d.unitsLabel,
    enhancementLabel: d.enhancementLabel,
    enhancementsLabel: d.enhancementsLabel,
    detachmentLabel: d.detachmentLabel,
  }
}

function summary(s: GameSystem): string {
  const parts = [
    s.unitStats.length > 0 ? `${s.unitStats.length} stats` : 'No stat line',
    s.weaponTypes.map((w) => w.name).join(' / ') || 'No weapon types',
    s.phases.length > 0 ? `${s.phases.length} phases` : 'Rounds only',
    `${s.rounds} rounds`,
    s.usesPoints ? (s.battleSizes.length > 0 ? `${s.battleSizes.length} sizes` : 'Custom points') : 'No points',
  ]
  return parts.join(' · ')
}

// Admin editor for game systems: unit editor templates and live game round structure.
export function GameSystemsAdmin() {
  const systems = useGameSystems()
  const [editing, setEditing] = useState<string | null>(null)
  const [draft, setDraft] = useState<Draft | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  function open(s: GameSystem | null) {
    const nextOrder = systems.filter((x) => x.key !== OTHER_SYSTEM).reduce((n, x) => Math.max(n, x.sortOrder + 1), 0)
    setEditing(s?.key ?? NEW)
    setDraft(draftOf(s, nextOrder))
    setError(null)
  }

  function close() {
    setEditing(null)
    setDraft(null)
    setError(null)
  }

  async function run(fn: () => Promise<unknown>) {
    setBusy(true)
    setError(null)
    try {
      await fn()
      await loadGameSystems(true)
      close()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not save the game system.')
    } finally {
      setBusy(false)
    }
  }

  const save = (d: Draft) =>
    run(() => (editing === NEW ? createGameSystem(systemOf(d)) : updateGameSystem(d.key, systemOf(d))))

  const remove = (d: Draft) => {
    if (!window.confirm(`Delete ${d.name}? This only works while no list, preset or game uses it.`)) return
    void run(() => deleteGameSystem(d.key))
  }

  const form = draft && (
    <SystemForm
      draft={draft}
      isNew={editing === NEW}
      busy={busy}
      error={error}
      onChange={setDraft}
      onSave={() => void save(draft)}
      onDelete={() => remove(draft)}
      onCancel={close}
    />
  )

  return (
    <div className="admin-systems">
      <div>
        <div className="admin-row-title">Game systems</div>
        <p className="vis-hint">
          Every list and game picks one. Stats, weapon types and labels shape the unit editor; phases and rounds shape live
          games.
        </p>
      </div>
      {systems.map((s) =>
        editing === s.key ? (
          <div key={s.key}>{form}</div>
        ) : (
          <div className="admin-invite" key={s.key}>
            <div className="admin-invite-main">
              <div className="admin-invite-label">{s.name}</div>
              <div className="admin-invite-meta">{summary(s)}</div>
            </div>
            <div className="admin-invite-actions">
              <button type="button" className="btn-sm" onClick={() => open(s)} disabled={busy}>
                Edit
              </button>
            </div>
          </div>
        ),
      )}
      {editing === NEW ? (
        form
      ) : (
        <button type="button" className="btn" onClick={() => open(null)} disabled={busy}>
          + New game system
        </button>
      )}
    </div>
  )
}

interface FormProps {
  draft: Draft
  isNew: boolean
  busy: boolean
  error: string | null
  onChange: (d: Draft) => void
  onSave: () => void
  onDelete: () => void
  onCancel: () => void
}

function SystemForm({ draft, isNew, busy, error, onChange, onSave, onDelete, onCancel }: FormProps) {
  const set = (p: Partial<Draft>) => onChange({ ...draft, ...p })
  const setType = (i: number, p: Partial<Draft['weaponTypes'][number]>) =>
    set({ weaponTypes: draft.weaponTypes.map((w, j) => (j === i ? { ...w, ...p } : w)) })
  const digits = (v: string) => v.replace(/[^0-9]/g, '')
  const setSize = (i: number, p: Partial<Draft['battleSizes'][number]>) =>
    set({ battleSizes: draft.battleSizes.map((b, j) => (j === i ? { ...b, ...p } : b)) })

  return (
    <form
      className="gs-form"
      onSubmit={(e) => {
        e.preventDefault()
        onSave()
      }}
    >
      <div className="gs-pair gs-name">
        <label>
          Name
          <input value={draft.name} maxLength={60} required onChange={(e) => set({ name: e.target.value })} autoFocus />
        </label>
        <label>
          Order
          <input inputMode="numeric" value={draft.sortOrder} onChange={(e) => set({ sortOrder: digits(e.target.value) })} />
        </label>
      </div>

      <label>
        Unit stat line
        <input
          value={draft.unitStats}
          placeholder="Comma separated, e.g. M, T, SV, W"
          onChange={(e) => set({ unitStats: e.target.value })}
        />
      </label>

      <fieldset className="gs-group">
        <legend>Weapon types</legend>
        {draft.weaponTypes.map((w, i) => (
          <div className="gs-weapon" key={i}>
            <input value={w.name} maxLength={30} placeholder="Type" aria-label="Weapon type name" onChange={(e) => setType(i, { name: e.target.value })} />
            <input
              value={w.columns}
              placeholder="Columns, e.g. Range, A, S"
              aria-label={`${w.name || 'Weapon type'} columns`}
              onChange={(e) => setType(i, { columns: e.target.value })}
            />
            <button
              type="button"
              className="icon-btn"
              aria-label={`Remove ${w.name || 'weapon type'}`}
              onClick={() => set({ weaponTypes: draft.weaponTypes.filter((_, j) => j !== i) })}
            >
              ×
            </button>
          </div>
        ))}
        {draft.weaponTypes.length < 6 && (
          <button
            type="button"
            className="link-button"
            onClick={() => set({ weaponTypes: [...draft.weaponTypes, { name: '', columns: '' }] })}
          >
            + Weapon type
          </button>
        )}
      </fieldset>

      <fieldset className="gs-group">
        <legend>Live games</legend>
        <label>
          Round phases
          <input
            value={draft.phases}
            placeholder="Comma separated; blank for rounds only"
            onChange={(e) => set({ phases: e.target.value })}
          />
        </label>
        <div className="gs-pair">
          <label>
            Rounds
            <input inputMode="numeric" value={draft.rounds} onChange={(e) => set({ rounds: digits(e.target.value) })} />
          </label>
          <label className="gs-check">
            <input
              type="checkbox"
              checked={draft.perPlayerTurns}
              onChange={(e) => set({ perPlayerTurns: e.target.checked })}
            />
            Each player takes a turn
          </label>
        </div>
      </fieldset>

      <fieldset className="gs-group">
        <legend>Points</legend>
        <label className="gs-check">
          <input type="checkbox" checked={draft.usesPoints} onChange={(e) => set({ usesPoints: e.target.checked })} />
          Games use points and CP
        </label>
        {draft.usesPoints && (
          <>
            {draft.battleSizes.map((b, i) => (
              <div className="gs-size" key={i}>
                <input value={b.name} maxLength={40} placeholder="Battle size" aria-label="Battle size name" onChange={(e) => setSize(i, { name: e.target.value })} />
                <input
                  inputMode="numeric"
                  value={b.points}
                  placeholder="Pts"
                  aria-label={`${b.name || 'Battle size'} points`}
                  onChange={(e) => setSize(i, { points: digits(e.target.value) })}
                />
                <button
                  type="button"
                  className="icon-btn"
                  aria-label={`Remove ${b.name || 'battle size'}`}
                  onClick={() => set({ battleSizes: draft.battleSizes.filter((_, j) => j !== i) })}
                >
                  ×
                </button>
              </div>
            ))}
            {draft.battleSizes.length < 8 && (
              <button
                type="button"
                className="link-button"
                onClick={() => set({ battleSizes: [...draft.battleSizes, { name: '', points: '' }] })}
              >
                + Battle size
              </button>
            )}
            <p className="vis-hint">New games pick one of these or a custom limit; with none, only a custom limit.</p>
          </>
        )}
      </fieldset>

      <fieldset className="gs-group">
        <legend>Field names</legend>
        <div className="gs-pair">
          <label>
            Unit
            <input value={draft.unitLabel} maxLength={30} onChange={(e) => set({ unitLabel: e.target.value })} />
          </label>
          <label>
            Units
            <input value={draft.unitsLabel} maxLength={30} onChange={(e) => set({ unitsLabel: e.target.value })} />
          </label>
          <label>
            Enhancement
            <input value={draft.enhancementLabel} maxLength={30} onChange={(e) => set({ enhancementLabel: e.target.value })} />
          </label>
          <label>
            Enhancements
            <input value={draft.enhancementsLabel} maxLength={30} onChange={(e) => set({ enhancementsLabel: e.target.value })} />
          </label>
          <label>
            Detachment
            <input value={draft.detachmentLabel} maxLength={30} onChange={(e) => set({ detachmentLabel: e.target.value })} />
          </label>
        </div>
      </fieldset>

      {error && <p className="builder-error">{error}</p>}

      <div className="gs-actions">
        <button type="submit" className="btn btn-primary" disabled={busy}>
          {isNew ? 'Create' : 'Save'}
        </button>
        <button type="button" className="btn" onClick={onCancel} disabled={busy}>
          Cancel
        </button>
        {!isNew && draft.key !== OTHER_SYSTEM && (
          <button type="button" className="btn-sm btn-danger" onClick={onDelete} disabled={busy}>
            Delete
          </button>
        )}
      </div>
    </form>
  )
}
