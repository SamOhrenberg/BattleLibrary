import type { GameSystem } from '../lib/gameSystems'
import { detachmentNames, type ArmyList } from '../lib/lists'
import type { SheetBlock, SheetContent } from './FitPages'
import { SheetHead } from './SheetHead'
import { Def, UnitRow } from './ListSheetParts'
import { abilityNames, plural, pointsText, printSections } from './units'

// The army roster: totals, rules summary and one row per unit.
export function listSheet(list: ArmyList, system: GameSystem): SheetContent {
  const entries = list.entries
  const models = entries.reduce((n, e) => n + (e.modelCount ?? 0), 0)
  const enhancements = entries.flatMap((e) => e.enhancements.map((x) => ({ x, unit: e.name })))
  const usesPoints = system.usesPoints || list.total > 0
  const showAbilities = entries.some((e) => abilityNames(e).length > 0)
  const detachmentPoints = list.detachments.reduce((n, d) => n + (d.points ?? 0), 0)
  const warlord = entries.find((e) => e.isWarlord)
  const dets = detachmentNames(list)
  const sections = printSections(list)

  const columns = [
    'minmax(0, 2fr)',
    usesPoints ? 'minmax(0, 0.5fr)' : null,
    showAbilities ? 'minmax(0, 2.75fr)' : 'minmax(0, 4.5fr)',
    showAbilities ? 'minmax(0, 2.2fr)' : null,
  ].filter(Boolean)
  const grid = { gridTemplateColumns: columns.join(' ') }

  const header = (
    <SheetHead
      title={list.name}
      sub={[
        list.factionName && list.factionName !== list.name ? list.factionName : null,
        dets ? `${dets} ${system.detachmentLabel.toLowerCase()}` : null,
        list.pointsLimit ? `${pointsText(list.pointsLimit)}-point army` : system.name,
      ]}
      tally={
        <>
          {usesPoints && <b>{list.pointsLimit ? `${pointsText(list.total)} / ${pointsText(list.pointsLimit)}` : `${pointsText(list.total)} pts`}</b>}
          {[
            plural(entries.length, system.unitLabel.toLowerCase(), system.unitsLabel.toLowerCase()),
            models > 0 ? plural(models, 'model', 'models') : null,
            enhancements.length > 0
              ? plural(enhancements.length, system.enhancementLabel.toLowerCase(), system.enhancementsLabel.toLowerCase())
              : null,
          ]
            .filter(Boolean)
            .join(' · ')}
        </>
      }
    />
  )

  const rules = list.detachments.filter((d) => d.rules?.trim())
  const army = (
    <div className={`ls-army${rules.length > 0 || list.notes ? '' : ' single'}`}>
      <div>
        <h2>Army</h2>
        <dl>
          {list.factionName && <Def term="Faction">{list.factionName}</Def>}
          {list.detachments.length > 0 && (
            <Def term={list.detachments.length > 1 ? `${system.detachmentLabel}s` : system.detachmentLabel}>
              {list.detachments.map((d, i) => (
                <span className="ls-line" key={i}>
                  {d.name}
                  {d.points != null && ` (${d.points} pts)`}
                </span>
              ))}
            </Def>
          )}
          {warlord && <Def term="Warlord">{warlord.name}</Def>}
          {enhancements.length > 0 && (
            <Def term={system.enhancementsLabel}>
              {enhancements.map(({ x, unit }, i) => (
                <span className="ls-line ls-bullet" key={i}>
                  {x.name}
                  {x.points != null && ` (${x.points})`} · {unit}
                </span>
              ))}
            </Def>
          )}
        </dl>
      </div>
      {(rules.length > 0 || list.notes) && (
        <div>
          <h2>Rules</h2>
          <dl className="ls-stack">
            {rules.map((d, i) => (
              <Def term={`${system.detachmentLabel} rule`} key={i}>
                {rules.length > 1 && <b>{d.name}: </b>}
                <span className="ls-pre">{d.rules}</span>
              </Def>
            ))}
            {list.notes && (
              <Def term="Notes">
                <span className="ls-pre">{list.notes}</span>
              </Def>
            )}
          </dl>
        </div>
      )}
    </div>
  )

  const blocks: SheetBlock[] = [
    { key: 'army', node: army },
    {
      key: 'units-head',
      keepWithNext: true,
      node: (
        <>
          <h2 className="ls-units-title">{system.unitsLabel}</h2>
          <div className="ls-row ls-thead" style={grid}>
            <span>{system.unitLabel}</span>
            {usesPoints && <span className="ls-num">Pts</span>}
            <span>Models &amp; wargear</span>
            {showAbilities && <span>Abilities</span>}
          </div>
        </>
      ),
    },
  ]
  for (const s of sections) {
    if (sections.length > 1) blocks.push({ key: `section-${s.name}`, keepWithNext: true, node: <h3 className="ls-section">{s.name}</h3> })
    for (const g of s.groups) {
      blocks.push({
        key: g.key,
        node: (
          <div className="ls-group">
            {g.rows.map((r) => (
              <UnitRow key={r.entry.id} row={r} grid={grid} usesPoints={usesPoints} showAbilities={showAbilities} />
            ))}
          </div>
        ),
      })
    }
  }
  blocks.push({
    key: 'foot',
    node: (
      <div className="ls-row ls-foot" style={grid}>
        <span>Total{models > 0 && ` · ${plural(models, 'model', 'models')}`}</span>
        {usesPoints && <span className="ls-num">{pointsText(list.total)}</span>}
        {usesPoints && (
          <span className="ls-foot-note">
            Points include {system.enhancementsLabel.toLowerCase()}
            {detachmentPoints > 0 && ` and ${detachmentPoints} ${system.detachmentLabel.toLowerCase()} points`}
          </span>
        )}
      </div>
    ),
  })

  return { name: 'Army list', className: 'sheet-list', header, blocks, columns: 1, maxFs: 10 }
}
