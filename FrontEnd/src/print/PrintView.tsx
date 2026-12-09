import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { useGameSystem } from '../lib/gameSystems'
import type { ArmyList } from '../lib/lists'
import { getRulesPack, type RulesPack } from '../lib/rulesPacks'
import { datasheetSheet } from './DatasheetSheet'
import { FitPages } from './FitPages'
import { PAPERS, type PaperId } from './fit'
import { listSheet } from './ListSheet'
import { referenceSheet } from './ReferenceSheet'
import './print.css'

type SheetId = 'list' | 'datasheets' | 'reference'

interface Prefs {
  paper: PaperId
  sheets: SheetId[]
}

const SHEETS: { id: SheetId; label: string }[] = [
  { id: 'list', label: 'Army list' },
  { id: 'datasheets', label: 'Datasheets' },
  { id: 'reference', label: 'Reference' },
]

const PREFS_KEY = 'printSheets'

function loadPrefs(): Prefs {
  const letterRegion = /^en-(US|CA)$|^es-(MX|US)$|^fr-CA$/i.test(navigator.language)
  const fallback: Prefs = { paper: letterRegion ? 'letter' : 'a4', sheets: ['list', 'datasheets', 'reference'] }
  try {
    const saved = JSON.parse(localStorage.getItem(PREFS_KEY) ?? 'null') as Partial<Prefs> | null
    return {
      paper: saved?.paper && saved.paper in PAPERS ? saved.paper : fallback.paper,
      sheets: Array.isArray(saved?.sheets) ? saved.sheets.filter((s) => SHEETS.some((x) => x.id === s)) : fallback.sheets,
    }
  } catch {
    return fallback
  }
}

// Printable sheets for a list, laid out on real paper sizes and shrunk to fit.
export function PrintView({ list, onClose }: { list: ArmyList; onClose: () => void }) {
  const system = useGameSystem(list.gameSystemKey)
  const [prefs, setPrefs] = useState(loadPrefs)
  const paper = PAPERS[prefs.paper]
  const pagesRef = useRef<HTMLDivElement>(null)
  const [zoom, setZoom] = useState(1)
  // The list's packs in its order; a pack that fails to load is left out.
  const packKeyIds = list.rulesPackIds.join(',')
  const [loaded, setLoaded] = useState<{ ids: string; packs: RulesPack[] }>({ ids: '', packs: [] })
  const packs = loaded.ids === packKeyIds ? loaded.packs : []

  useEffect(() => {
    if (!packKeyIds) return
    let live = true
    Promise.all(packKeyIds.split(',').map((id) => getRulesPack(id).catch(() => null))).then(
      (all) => live && setLoaded({ ids: packKeyIds, packs: all.filter((p): p is RulesPack => p !== null) }),
    )
    return () => {
      live = false
    }
  }, [packKeyIds])

  useEffect(() => {
    localStorage.setItem(PREFS_KEY, JSON.stringify(prefs))
  }, [prefs])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', onKey)
    document.body.classList.add('printing-sheets')
    return () => {
      window.removeEventListener('keydown', onKey)
      document.body.classList.remove('printing-sheets')
    }
  }, [onClose])

  // Previews shrink to the screen; printing uses the real size.
  useLayoutEffect(() => {
    const el = pagesRef.current
    if (!el) return
    const update = () => {
      const pad = parseFloat(getComputedStyle(el).paddingLeft) + parseFloat(getComputedStyle(el).paddingRight)
      setZoom(Math.min(1, (el.clientWidth - pad) / (paper.width * 96)))
    }
    update()
    const ro = new ResizeObserver(update)
    ro.observe(el)
    return () => ro.disconnect()
  }, [paper])

  const sheets = useMemo(
    () =>
      SHEETS.filter((s) => prefs.sheets.includes(s.id)).map((s) =>
        s.id === 'list'
          ? listSheet(list, system)
          : s.id === 'datasheets'
            ? datasheetSheet(list, system, packs)
            : referenceSheet(list, system, packs),
      ),
    [list, system, packs, prefs.sheets],
  )

  const toggle = (id: SheetId) =>
    setPrefs((p) => ({
      ...p,
      sheets: p.sheets.includes(id) ? p.sheets.filter((s) => s !== id) : SHEETS.map((s) => s.id).filter((s) => s === id || p.sheets.includes(s)),
    }))

  return createPortal(
    <div className="print-view">
      <style>{`@page { size: ${paper.css}; margin: 0; }`}</style>
      <header className="pv-bar">
        <button type="button" className="play-back" aria-label="Close print sheets" onClick={onClose}>
          <span aria-hidden="true">‹</span>
        </button>
        <div className="play-title">
          <h2>Print sheets</h2>
          <span className="play-sub">{list.name}</span>
        </div>
        <button type="button" className="btn btn-primary pv-print" disabled={sheets.length === 0} onClick={() => window.print()}>
          Print
        </button>
      </header>

      <div className="pv-controls">
        <div className="pv-sheets" role="group" aria-label="Sheets to print">
          {SHEETS.map((s) => (
            <button
              key={s.id}
              type="button"
              className={`pv-chip${prefs.sheets.includes(s.id) ? ' on' : ''}`}
              aria-pressed={prefs.sheets.includes(s.id)}
              onClick={() => toggle(s.id)}
            >
              {s.label}
            </button>
          ))}
        </div>
        <div className="pv-seg" role="group" aria-label="Paper size">
          {Object.values(PAPERS).map((p) => (
            <button
              key={p.id}
              type="button"
              className={prefs.paper === p.id ? 'active' : ''}
              aria-pressed={prefs.paper === p.id}
              onClick={() => setPrefs((x) => ({ ...x, paper: p.id }))}
            >
              {p.label}
            </button>
          ))}
        </div>
      </div>

      {prefs.sheets.includes('reference') && list.rulesPackIds.length === 0 && (
        <p className="pv-note">No rules pack yet, so the reference sheet has no army rules or stratagems. Pick or make one under the list's Details.</p>
      )}

      <div className="pv-pages" ref={pagesRef}>
        {sheets.length === 0 && <p className="pv-empty">Pick a sheet to print.</p>}
        {sheets.map((s) => (
          <FitPages key={s.name} sheet={s} paper={paper} zoom={zoom} />
        ))}
      </div>
    </div>,
    document.body,
  )
}
