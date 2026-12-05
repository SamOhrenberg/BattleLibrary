import type { ArmyList, ListEntry, ListForce } from '../lib/lists'

export interface EntryItem {
  entry: ListEntry
  // Units attached to this one, shown with it.
  attached: ListEntry[]
  // Units riding in this one, each with its attached units.
  passengers: EntryItem[]
}

export interface EntrySection {
  force: ListForce
  items: EntryItem[]
}

// Groups a list's entries by section, in saved order, nesting attached units
// under the unit they join and passengers under their transport. A link to a
// missing unit, or to one that is itself nested, is shown standalone.
export function entryTree(list: ArmyList): { sections: EntrySection[] } {
  const ordered = [...list.entries].sort((a, b) => a.sortOrder - b.sortOrder)
  const byId = new Map(ordered.map((e) => [e.id, e]))
  const isAttached = (e: ListEntry) => !!e.attachedToEntryId && byId.has(e.attachedToEntryId)
  const transportOf = (e: ListEntry) => {
    const t = e.embarkedInEntryId ? byId.get(e.embarkedInEntryId) : undefined
    return t && !isAttached(t) && !isAttached(e) && !t.embarkedInEntryId ? t : undefined
  }

  const attachedTo = new Map<string, ListEntry[]>()
  for (const e of ordered) {
    if (isAttached(e)) attachedTo.set(e.attachedToEntryId!, [...(attachedTo.get(e.attachedToEntryId!) ?? []), e])
  }
  const passengersOf = new Map<string, ListEntry[]>()
  for (const e of ordered) {
    const t = transportOf(e)
    if (t) passengersOf.set(t.id, [...(passengersOf.get(t.id) ?? []), e])
  }
  const item = (entry: ListEntry): EntryItem => ({
    entry,
    attached: attachedTo.get(entry.id) ?? [],
    passengers: (passengersOf.get(entry.id) ?? []).map((p) => ({ entry: p, attached: attachedTo.get(p.id) ?? [], passengers: [] })),
  })

  const forces = [...list.forces].sort((a, b) => a.sortOrder - b.sortOrder)
  const forceIds = new Set(forces.map((f) => f.id))
  const sections = forces.map((force, i) => ({
    force,
    items: ordered
      // Entries whose section is missing fall into the first one.
      .filter((e) => !isAttached(e) && !transportOf(e) && (e.forceId === force.id || (i === 0 && !forceIds.has(e.forceId))))
      .map(item),
  }))
  return { sections }
}

// Every entry id in an item, in display order.
export const itemIds = (item: EntryItem): string[] => [
  item.entry.id,
  ...item.attached.map((a) => a.id),
  ...item.passengers.flatMap(itemIds),
]

// An item's units: its own entry, those attached, and everyone aboard.
export const itemEntries = (item: EntryItem): ListEntry[] => [
  item.entry,
  ...item.attached,
  ...item.passengers.flatMap(itemEntries),
]
