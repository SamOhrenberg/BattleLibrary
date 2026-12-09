import type { GameSystem } from '../lib/gameSystems'
import { detachmentNames, type ArmyList } from '../lib/lists'
import type { SheetBlock, SheetContent } from './FitPages'
import { SheetHead } from './SheetHead'
import { DatasheetCard, type PackText } from './DatasheetCard'
import { mergePacks, packRuleText, type RulesPack } from '../lib/rulesPacks'
import { packEnhancement } from './reference'
import { pointsText, printSections } from './units'

// One card per unit with its stats, weapons, abilities and keywords, two columns a page.
export function datasheetSheet(list: ArmyList, system: GameSystem, packs: RulesPack[]): SheetContent {
  const usesPoints = system.usesPoints || list.total > 0
  const set = packs.length > 0 ? mergePacks(packs) : null
  const packText: PackText = {
    ability: (name) => packRuleText(set, name),
    enhancement: (name) => packEnhancement(list, set, name)?.effect ?? null,
  }
  const ledBy = new Map<string, string[]>()
  for (const e of list.entries) {
    if (e.attachedToEntryId) ledBy.set(e.attachedToEntryId, [...(ledBy.get(e.attachedToEntryId) ?? []), e.name])
  }
  const rows = printSections(list).flatMap((s) => s.groups.flatMap((g) => g.rows))
  const blocks: SheetBlock[] = rows.map((row) => ({
    key: row.entry.id,
    node: <DatasheetCard row={row} system={system} usesPoints={usesPoints} ledBy={ledBy.get(row.entry.id) ?? []} packText={packText} />,
  }))

  const header = (
    <SheetHead
      title={list.name}
      sub={[
        'Datasheets',
        detachmentNames(list),
        usesPoints ? (list.pointsLimit ? `${pointsText(list.total)} / ${pointsText(list.pointsLimit)} pts` : `${pointsText(list.total)} pts`) : null,
      ]}
    />
  )
  return { name: 'Datasheets', className: 'sheet-ds', header, blocks, columns: 2, maxFs: 8 }
}
