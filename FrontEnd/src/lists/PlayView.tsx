import { useEffect, useMemo } from 'react'
import { createPortal } from 'react-dom'
import { systemName, useGameSystems } from '../lib/gameSystems'
import { detachmentNames, type ArmyList, type ListEntry } from '../lib/lists'
import { OverflowMenu } from '../ui/OverflowMenu'
import { entryTree, type EntryItem } from './entryTree'

// A read-optimized, printable view of the list: one card per unit, grouped by
// section, with attached units kept together and passengers inside their transport.
// `context` adds a lead-in to the subtitle, e.g. the live game's name and round.
export function PlayView({ list, context, onClose }: { list: ArmyList; context?: string; onClose: () => void }) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])

  useGameSystems()
  const { sections } = useMemo(() => entryTree(list), [list])
  const multi = sections.length > 1
  const sub = [
    context,
    list.factionName || systemName(list.gameSystemKey),
    detachmentNames(list),
    list.total > 0 ? `${list.total} pts` : null,
  ].filter(Boolean)

  // Portaled to body so a themed .card can't anchor or clip the full-screen view.
  return createPortal(
    <div className="play-view">
      <header className="play-head">
        <button type="button" className="play-back" aria-label="Close play view" onClick={onClose}>
          <span aria-hidden="true">‹</span>
        </button>
        <div className="play-title">
          <h2>{list.name}</h2>
          <span className="play-sub">{sub.join(' · ')}</span>
        </div>
        <div className="play-actions">
          <OverflowMenu label="More play view actions" items={[{ label: 'Print', onSelect: () => window.print() }]} />
        </div>
      </header>

      {list.notes && <p className="play-notes">{list.notes}</p>}

      {list.detachments.length > 0 && (
        <div className="play-detachments">
          {list.detachments.map((d, i) => (
            <article className="play-card play-detachment" key={i}>
              <div className="pc-head">
                <h4>{d.name}</h4>
                {d.points != null && <span className="pc-pts">{d.points} pts</span>}
              </div>
              {d.rules && <p className="pc-enh-text">{d.rules}</p>}
            </article>
          ))}
        </div>
      )}

      <div className="play-cards">
        {sections.map((section) => (
          <div className="play-force-section" key={section.force.id}>
            {multi && <h3 className="play-force">{section.force.name}</h3>}
            <div className="play-group-cards">
              {section.items.map((item) =>
                item.passengers.length > 0 ? (
                  <div className="play-transport" key={item.entry.id}>
                    <span className="play-attached-label">Transport</span>
                    <PlayGroup item={item} />
                    <div className="play-embarked">
                      <span className="play-attached-label">Embarked</span>
                      {item.passengers.map((p) => (
                        <PlayGroup key={p.entry.id} item={p} />
                      ))}
                    </div>
                  </div>
                ) : (
                  <PlayGroup key={item.entry.id} item={item} />
                ),
              )}
            </div>
          </div>
        ))}
        {list.entries.length === 0 && <p className="hint">No units in this list.</p>}
      </div>
    </div>,
    document.body,
  )
}

function PlayGroup({ item }: { item: EntryItem }) {
  if (item.attached.length === 0) return <PlayCard entry={item.entry} />
  return (
    <div className="play-attached">
      <span className="play-attached-label">Attached unit</span>
      {item.attached.map((a) => (
        <PlayCard key={a.id} entry={a} />
      ))}
      <PlayCard entry={item.entry} />
    </div>
  )
}

function PlayCard({ entry }: { entry: ListEntry }) {
  const wargear = (entry.wargear ?? '').split('\n').map((w) => w.trim()).filter(Boolean)
  return (
    <article className="play-card">
      <div className="pc-head">
        <h4>
          {entry.name}
          {entry.modelCount != null && entry.modelCount > 1 && (
            <span className="pc-models"> · {entry.modelCount} models</span>
          )}
        </h4>
        {(entry.points != null || entry.enhancements.length > 0) && <span className="pc-pts">{entry.cost} pts</span>}
      </div>

      {(entry.isWarlord || entry.enhancements.length > 0) && (
        <div className="pc-badges">
          {entry.isWarlord && <span className="badge-warlord">★ Warlord</span>}
          {entry.enhancements.map((x, i) => (
            <span className="badge-enh" key={i}>{x.name}</span>
          ))}
        </div>
      )}

      {entry.enhancements
        .filter((x) => x.text)
        .map((x, i) => (
          <p className="pc-enh-text" key={i}>
            <b>{x.name}:</b> {x.text}
          </p>
        ))}

      {wargear.length > 0 && (
        <ul className="pc-wargear-list">
          {wargear.map((w, i) => (
            <li key={i}>{w}</li>
          ))}
        </ul>
      )}
      {entry.notes && <div className="pc-note">{entry.notes}</div>}
    </article>
  )
}
