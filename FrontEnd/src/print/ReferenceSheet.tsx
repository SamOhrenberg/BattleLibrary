import type { GameSystem } from '../lib/gameSystems'
import { detachmentNames, type ArmyList } from '../lib/lists'
import { mergePacks, type PackSource, type RulesPack } from '../lib/rulesPacks'
import type { SheetBlock, SheetContent } from './FitPages'
import { SheetHead } from './SheetHead'
import { Checklist, Enhancements, Lookup, RuleBlock, Sources, StratagemHead, StratagemRow, type PrintEnhancement } from './ReferenceParts'
import { listDetachments, lookupRows, packEnhancement, packFor, turnChecklist } from './reference'
import { pointsText } from './units'

const dateText = (iso: string) => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })

// "Codex, Dataslate 1.2, retrieved 1 Dec 2026, example.com/codex".
function sourceText(source: PackSource | null | undefined): string | null {
  if (!source) return null
  const parts = [
    source.name,
    source.version,
    source.retrieved ? `retrieved ${dateText(`${source.retrieved}T12:00:00`)}` : null,
    source.url?.replace(/^https?:\/\//, ''),
  ]
  return parts.filter(Boolean).join(', ') || null
}

// Rules at a glance: a turn checklist, the packs' rules, enhancements, stratagems and a keyword lookup.
// Several packs read as one, the first pack's copy winning.
export function referenceSheet(list: ArmyList, system: GameSystem, packs: RulesPack[]): SheetContent {
  const usesPoints = system.usesPoints || list.total > 0
  const set = packs.length > 0 ? mergePacks(packs) : null
  const { rules, stratagems } = packFor(list, set)
  const phases = turnChecklist(list, system, set)
  const enhancements: PrintEnhancement[] = list.entries.flatMap((e) =>
    e.enhancements.map((x) => ({
      name: x.name,
      points: x.points,
      unit: e.name,
      text: x.text || packEnhancement(list, set, x.name)?.effect || null,
    })),
  )
  const lookup = lookupRows(list, system, set?.lookupKeywords ?? [])
  const sources = packs.map((p) => `${p.name}: ${[sourceText(p.source), `updated ${dateText(p.updatedAt)}`].filter(Boolean).join('; ')}`)
  const updated = packs.length > 0 ? packs.map((p) => p.updatedAt).sort().at(-1)! : null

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
  if (blocks.length > 0 && sources.length > 0) blocks.push({ key: 'sources', node: <Sources lines={sources} /> })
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
        list.gameMode,
        usesPoints ? (list.pointsLimit ? `${pointsText(list.total)} / ${pointsText(list.pointsLimit)} pts` : `${pointsText(list.total)} pts`) : null,
        updated ? `rules updated ${dateText(updated)}` : null,
      ]}
      tally={set?.legend}
    />
  )
  return { name: 'Reference', className: 'sheet-ref', header, blocks, columns: 1, maxFs: 8 }
}
