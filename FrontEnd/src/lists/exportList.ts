import { mcpOn } from '../lib/features'
import { systemName } from '../lib/gameSystems'
import type { ArmyList, ListEntry } from '../lib/lists'
import { entryTree } from './entryTree'

// Renders a list to a plain-text block for sharing.
export function listToText(list: ArmyList): string {
  const lines: string[] = []
  const pts = list.total > 0 || list.pointsLimit != null
  lines.push(`${list.name}${pts ? ` - ${list.total}${list.pointsLimit != null ? `/${list.pointsLimit}` : ''} pts` : ''}`)
  lines.push([systemName(list.gameSystemKey), list.factionName].filter(Boolean).join(' · '))
  for (const d of list.detachments) {
    lines.push(`Detachment: ${d.name}${d.points != null ? ` (${d.points} pts)` : ''}`)
    for (const r of (d.rules ?? '').split('\n').map((x) => x.trim()).filter(Boolean)) lines.push(`  ${r}`)
  }
  if (list.aiRead && mcpOn()) lines.push('AI read: an AI assistant has been shown this list')
  if (list.aiEdited && mcpOn()) lines.push('AI edited: an AI assistant has changed this list')
  if (list.notes) lines.push('', list.notes)
  lines.push('')

  function printEntry(e: ListEntry, indent: string) {
    const meta = [
      e.modelCount != null ? `${e.modelCount} ${e.modelCount === 1 ? 'model' : 'models'}` : null,
      e.points != null || e.enhancements.length > 0 ? `${e.cost} pts` : null,
    ].filter(Boolean)
    lines.push(`${indent}${e.name}${meta.length > 0 ? ` (${meta.join(', ')})` : ''}`)
    const sub = indent + '  '
    if (e.isWarlord) lines.push(`${sub}Warlord`)
    for (const x of e.enhancements) {
      lines.push(`${sub}Enhancement: ${x.name}${x.points != null ? ` (${x.points} pts)` : ''}`)
      if (x.text) lines.push(`${sub}  ${x.text.replace(/\s+/g, ' ')}`)
    }
    for (const w of (e.wargear ?? '').split('\n').map((x) => x.trim()).filter(Boolean)) {
      lines.push(`${sub}- ${w}`)
    }
    if (e.notes) lines.push(`${sub}Note: ${e.notes}`)
  }

  const { sections } = entryTree(list)
  const multi = sections.length > 1
  for (const section of sections) {
    if (multi) lines.push(`== ${section.force.name} ==`)
    for (const item of section.items) {
      printEntry(item.entry, '')
      for (const a of item.attached) printEntry(a, '  + ')
      if (item.passengers.length > 0) lines.push('  Embarked:')
      for (const p of item.passengers) {
        printEntry(p.entry, '    ')
        for (const a of p.attached) printEntry(a, '    + ')
      }
    }
    if (multi) lines.push('')
  }
  return lines.join('\n').trimEnd() + '\n'
}
