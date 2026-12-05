import { useMcpOn } from '../lib/features'
import './ai-tag.css'

// Marks a list that an AI assistant has changed through a connected app. Hidden
// while the instance has AI assistant access turned off.
export function AiEditedTag() {
  if (!useMcpOn()) return null
  return (
    <span className="ai-tag" title="Changed by an AI assistant through a connected app">
      AI edited
    </span>
  )
}
