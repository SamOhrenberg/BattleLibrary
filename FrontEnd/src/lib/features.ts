import { useEffect, useSyncExternalStore } from 'react'
import { apiGet } from './api'

// Optional features this instance has on; null until the server answers.
export interface SiteFeatures {
  mcp: boolean
}

let features: SiteFeatures | null = null
let loading: Promise<void> | null = null
const listeners = new Set<() => void>()

function subscribe(listener: () => void) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

// Fetches once per page load unless forced.
export function loadFeatures(force = false): Promise<void> {
  if (!loading || force) {
    loading = apiGet<SiteFeatures>('/api/features')
      .then((next) => {
        features = next
        listeners.forEach((l) => l())
      })
      .catch(() => {
        loading = null
      })
  }
  return loading
}

export function useFeatures(): SiteFeatures | null {
  useEffect(() => {
    void loadFeatures()
  }, [])
  return useSyncExternalStore(subscribe, () => features)
}

// AI assistant access and every mention of it stay hidden until the server says it is on.
export const mcpOn = () => features?.mcp === true

export const useMcpOn = () => useFeatures()?.mcp === true
