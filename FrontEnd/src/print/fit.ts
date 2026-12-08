export type PaperId = 'letter' | 'a4'

export interface Paper {
  id: PaperId
  label: string
  // Page size in inches and the CSS @page size keyword.
  width: number
  height: number
  css: string
}

export const PAPERS: Record<PaperId, Paper> = {
  letter: { id: 'letter', label: 'Letter', width: 8.5, height: 11, css: 'letter' },
  a4: { id: 'a4', label: 'A4', width: 8.27, height: 11.69, css: 'A4' },
}

// Page margin in inches, inside the printed page box.
export const MARGIN = 0.35

// Text never shrinks below this size, in points.
export const MIN_FS = 6.5

const PX_PER_IN = 96

// Room for rounding differences between screen and print layout.
const SAFETY = 0.985

export const contentHeightPx = (paper: Paper) => (paper.height - 2 * MARGIN) * PX_PER_IN * SAFETY

export interface PackBlock {
  height: number
  // Moves to the next column with the block after it rather than end a column alone.
  keepWithNext?: boolean
}

// Page, then column, then block indices.
export type PageLayout = number[][][]

// Fills each column top to bottom in order, then the next column, then a new page.
// A block never splits; one taller than a column gets a column to itself.
export function pack(blocks: PackBlock[], columns: number, columnHeight: number): PageLayout {
  const newPage = () => Array.from({ length: columns }, () => [] as number[])
  const pages: PageLayout = [newPage()]
  let col = 0
  let used = 0
  blocks.forEach((b, i) => {
    const next = b.keepWithNext ? blocks[i + 1] : undefined
    const need = b.height + (next ? next.height : 0)
    if (used > 0 && used + need > columnHeight) {
      col += 1
      if (col === columns) {
        pages.push(newPage())
        col = 0
      }
      used = 0
    }
    pages[pages.length - 1][col].push(i)
    used += b.height
  })
  return pages
}

export interface Measured {
  header: number
  blocks: PackBlock[]
}

export interface FitResult {
  fs: number
  pages: PageLayout
  // Some block is taller than a column even at the smallest text.
  tooTall: boolean
}

// The largest text size, from max down to MIN_FS, that needs no more pages than
// the smallest text would.
export function fitPages(measure: (fs: number) => Measured, maxFs: number, columns: number, pageHeight: number): FitResult {
  const layoutAt = (fs: number) => {
    const m = measure(fs)
    const columnHeight = pageHeight - m.header
    return { pages: pack(m.blocks, columns, columnHeight), tooTall: m.blocks.some((b) => b.height > columnHeight) }
  }
  const floor = layoutAt(MIN_FS)
  const target = floor.pages.length
  const top = layoutAt(maxFs)
  if (top.pages.length <= target) return { fs: maxFs, ...top }

  let lo = MIN_FS
  let hi = maxFs
  for (let i = 0; i < 8; i++) {
    const mid = (lo + hi) / 2
    if (layoutAt(mid).pages.length <= target) lo = mid
    else hi = mid
  }
  const fs = Math.floor(lo * 10) / 10
  return { fs, ...layoutAt(fs) }
}
