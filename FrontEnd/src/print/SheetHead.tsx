import type { ReactNode } from 'react'

// A sheet's title bar: title and subtitle on the left, a tally or legend on the right.
export function SheetHead({ title, sub, tally }: { title: string; sub: (string | null | false)[]; tally?: ReactNode }) {
  const subText = sub.filter(Boolean).join(' · ')
  return (
    <header className="ps-head">
      <h1>
        {title}
        {subText && <small>{subText}</small>}
      </h1>
      {tally && <div className="ps-tally">{tally}</div>}
    </header>
  )
}
