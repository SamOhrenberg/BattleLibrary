import { useMcpOn } from '../lib/features'
import './ai-tag.css'

// Marks a list an AI assistant has been shown or changed through a connected
// app. Hidden while the instance has AI assistant access turned off.
export function AiTags({ read, edited }: { read: boolean; edited: boolean }) {
  const on = useMcpOn()
  if (!on || (!read && !edited)) return null
  return (
    <>
      {read && (
        <span className="ai-tag" title="Shown to an AI assistant through a connected app">
          AI read
        </span>
      )}
      {edited && (
        <span className="ai-tag" title="Changed by an AI assistant through a connected app">
          AI edited
        </span>
      )}
    </>
  )
}
