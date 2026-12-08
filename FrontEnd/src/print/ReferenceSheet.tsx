import type { GameSystem } from '../lib/gameSystems'
import { detachmentNames, type ArmyList } from '../lib/lists'
import type { RulesPack } from '../lib/rulesPacks'
import type { SheetBlock, SheetContent } from './FitPages'
import { SheetHead } from './SheetHead'
import { Checklist, Enhancements, Lookup, RuleBlock, StratagemHead, StratagemRow, type PrintEnhancement } from './ReferenceParts'
import { listDetachments, lookupRows, packFor, turnChecklist } from './reference'
import { pointsText } from './units'

// Rules at a glance: a turn checklist, the pack's rules, enhancements, stratagems and a keyword lookup.
export function referenceSheet(list: ArmyList, system: GameSystem, pack: RulesPack | null): SheetContent {
  const usesPoints = system.usesPoints || list.total > 0
  const { rules, stratagems } = packFor(list, pack)
  const phases = turnChecklist(list, system, pack)
  const enhancements: PrintEnhancement[] = list.entries.flatMap((e) =>
    e.enhancements.map((x) => ({ name: x.name, points: x.points, unit: e.name, text: x.text ?? null })),
  )
  const lookup = lookupRows(list, system, pack?.lookupKeywords ?? [])

  const blocks: SheetBlock[] = []
  if (phases.length > 0) blocks.push({ key: 'checklist', node: <Checklist phases={phases} /> })
  rules.forEach((r, i) => blocks.push({ key: `rule${i}`, node: <RuleBlock rule={r} /> }))
  if (enhancements.length > 0) {
    const pts = enhancements.reduce((n, x) => n + (x.points ?? 0), 0)
    const aside = [`${enhancements.length} taken`, usesPoints && pts > 0 ? `${pointsText(pts)} pts` : null].filter(Boolean).join(' · ')
    blocks.push({ key: 'enh', node: <Enhancements title={system.enhancementsLabel} aside={aside} items={enhancements} /> })
  }
  if (stratagems.length > 0) {
    blocks.push({ key: 'strat', node: <StratagemHead aside={listDetachments(list).join(' + ') || null} />, keepWithNext: true })
    stratagems.forEach((s, i) =>
      blocks.push({ key: `strat${i}`, node: <StratagemRow s={s} first={i === 0} last={i === stratagems.length - 1} /> }),
    )
  }
  if (lookup.length > 0) blocks.push({ key: 'lookup', node: <Lookup rows={lookup} /> })
  if (blocks.length === 0) {
    blocks.push({
      key: 'empty',
      node: <p className="pr-empty">Nothing to show yet. Pick a rules pack under the list's Details, or give abilities a turn checklist phase.</p>,
    })
  }

  const dets = detachmentNames(list)
  const header = (
    <SheetHead
      title={list.name}
      sub={[
        'Rules reference',
        dets || null,
        usesPoints ? (list.pointsLimit ? `${pointsText(list.total)} / ${pointsText(list.pointsLimit)} pts` : `${pointsText(list.total)} pts`) : null,
      ]}
      tally={pack?.legend}
    />
  )
  return { name: 'Reference', className: 'sheet-ref', header, blocks, columns: 1, maxFs: 8 }
}
