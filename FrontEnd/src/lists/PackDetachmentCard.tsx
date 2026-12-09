import { packKey, type PackDetachment } from '../lib/rulesPacks'

export const OTHER_DETACHMENT = '__other__'

interface Props {
  draft: { name: string; points: string; rules: string }
  label: string
  // Pack detachments this card may pick: its own plus any not taken.
  options: PackDetachment[]
  // Names of the pack rules this detachment brings.
  rules: string[]
  note: string | null
  onPick: (value: string) => void
  onRules: (rules: string) => void
  onBlur: () => void
  onRemove: (() => void) | null
}

// A detachment picked from the list's rules packs; its points and rules come from the pack.
export function PackDetachmentCard({ draft, label, options, rules, note, onPick, onRules, onBlur, onRemove }: Props) {
  const current = options.find((o) => !!packKey(draft.name) && packKey(o.name) === packKey(draft.name))
  return (
    <div className="ds-card">
      <div className="ds-row">
        <select
          className="ds-grow"
          value={current?.name ?? ''}
          aria-label={`${label} name`}
          onChange={(e) => onPick(e.target.value)}
        >
          <option value="">Choose a {label.toLowerCase()}</option>
          {options.map((o) => (
            <option key={o.name} value={o.name}>
              {o.name}
              {o.points != null ? ` (${o.points} pts)` : ''}
            </option>
          ))}
          <option value={OTHER_DETACHMENT}>Other (type it in)</option>
        </select>
        {onRemove && (
          <button type="button" className="icon-btn ds-x" aria-label={`Remove ${label.toLowerCase()}`} onClick={onRemove}>
            ×
          </button>
        )}
      </div>
      {current && (
        <div className="pack-det-info">
          {note && <p>{note}</p>}
          <p>
            {rules.length > 0
              ? `Rules from the pack: ${rules.join(', ')}. They print on the reference sheet.`
              : 'The pack has no rules for it yet.'}
          </p>
        </div>
      )}
      {draft.rules.trim() && (
        <textarea
          rows={3}
          value={draft.rules}
          maxLength={4000}
          aria-label={`${label} rules`}
          onChange={(e) => onRules(e.target.value)}
          onBlur={onBlur}
        />
      )}
    </div>
  )
}
