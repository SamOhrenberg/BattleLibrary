import { useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { contentHeightPx, fitPages, type FitResult, type Paper } from './fit'

export interface SheetBlock {
  key: string
  node: ReactNode
  keepWithNext?: boolean
}

export interface SheetContent {
  name: string
  className: string
  header: ReactNode
  blocks: SheetBlock[]
  columns: number
  // Text size in points when everything fits.
  maxFs: number
}

const sameFit = (a: FitResult | null, b: FitResult) =>
  !!a && a.fs === b.fs && a.tooTall === b.tooTall && JSON.stringify(a.pages) === JSON.stringify(b.pages)

// Lays a sheet out on paper-sized pages: measures its blocks off screen, picks
// the largest text that fits, and fills columns and pages in order.
export function FitPages({ sheet, paper, zoom }: { sheet: SheetContent; paper: Paper; zoom: number }) {
  const measureRef = useRef<HTMLDivElement>(null)
  const [fit, setFit] = useState<FitResult | null>(null)
  // Re-renders once fonts load, so they are measured with the right metrics.
  const [fontsReady, setFontsReady] = useState(false)

  useLayoutEffect(() => {
    let live = true
    void document.fonts?.ready.then(() => live && setFontsReady(true))
    return () => {
      live = false
    }
  }, [])

  useLayoutEffect(() => {
    const root = measureRef.current
    if (!root) return
    const head = root.querySelector<HTMLElement>('.ps-head-wrap')!
    const els = [...root.querySelectorAll<HTMLElement>('.ps-col > .ps-block')]
    const measure = (fs: number) => {
      root.style.setProperty('--fs', String(fs))
      return {
        header: head.offsetHeight,
        blocks: els.map((el, i) => ({ height: el.offsetHeight, keepWithNext: sheet.blocks[i]?.keepWithNext })),
      }
    }
    const next = fitPages(measure, sheet.maxFs, sheet.columns, contentHeightPx(paper))
    setFit((prev) => (sameFit(prev, next) ? prev : next))
  }, [sheet, paper, fontsReady])

  // A hair under the paper height so a full page never spills a blank one.
  const pageStyle = { width: `${paper.width}in`, height: `calc(${paper.height}in - 2px)` }
  // Previews shrink with a transform rather than CSS zoom: zoomed text lays out
  // taller than measured, and transforms keep the full-size layout.
  const frameStyle = { width: `calc(${paper.width}in * ${zoom})`, height: `calc((${paper.height}in - 2px) * ${zoom})` }
  const scaleStyle = { transform: `scale(${zoom})` }
  const cols = { gridTemplateColumns: `repeat(${sheet.columns}, minmax(0, 1fr))` }
  const pages = fit?.pages ?? []

  return (
    <section className="ps-sheet" aria-label={sheet.name}>
      <div className="ps-sheet-label">
        <span>{sheet.name}</span>
        {fit && (
          <span className="ps-sheet-info">
            {pages.length === 1 ? '1 page' : `${pages.length} pages`} · {fit.fs} pt text
          </span>
        )}
      </div>
      {fit && pages.length > 1 && (
        <p className="ps-warn">Too much for one page even at the smallest text, so it continues onto {pages.length} pages.</p>
      )}
      {fit?.tooTall && <p className="ps-warn">Something is taller than a whole page and gets cut off at the bottom.</p>}

      {/* Off-screen copy at column width, used only for measuring. */}
      <div className="ps-measure" aria-hidden="true">
        <div className={`ps-page ${sheet.className}`} style={pageStyle} ref={measureRef}>
          <div className="ps-head-wrap">{sheet.header}</div>
          <div className="ps-cols" style={cols}>
            <div className="ps-col">
              {sheet.blocks.map((b) => (
                <div className="ps-block" key={b.key}>
                  {b.node}
                </div>
              ))}
            </div>
          </div>
        </div>
      </div>

      {fit &&
        pages.map((page, p) => (
          <div className="ps-zoom" style={frameStyle} key={p}>
            <div className={`ps-page ${sheet.className}`} style={{ ...pageStyle, ...scaleStyle, ['--fs' as string]: fit.fs }}>
              <div className="ps-head-wrap">{sheet.header}</div>
              <div className="ps-cols" style={cols}>
                {page.map((col, c) => (
                  <div className="ps-col" key={c}>
                    {col.map((i) => (
                      <div className="ps-block" key={sheet.blocks[i].key}>
                        {sheet.blocks[i].node}
                      </div>
                    ))}
                  </div>
                ))}
              </div>
            </div>
          </div>
        ))}
    </section>
  )
}
