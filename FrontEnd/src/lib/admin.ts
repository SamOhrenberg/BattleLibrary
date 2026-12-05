import { ApiError, authFetch } from './api'
import type { GameSystem } from './gameSystems'

// Site-admin API (registration toggle + invites). All calls require an admin
// session; the server authorizes by the admin flag on the user.

export interface AdminSettings {
  registrationOpen: boolean
  // The admin's switch for AI assistant access (MCP).
  mcpEnabled: boolean
  // False when MCP_ENABLED=false turns it off for the whole server.
  mcpAllowedByServer: boolean
}

export interface Invite {
  id: string
  token: string
  email: string | null
  expiresAt: string | null
  maxUses: number
  useCount: number
  revoked: boolean
  usable: boolean
  createdAt: string
}

export interface CreateInviteInput {
  email?: string | null
  maxUses?: number
  expiresInDays?: number
}

async function send<T>(path: string, method: string, body?: unknown): Promise<T> {
  const res = await authFetch(path, {
    method,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  if (!res.ok) {
    let message = `Request failed (${res.status})`
    try {
      const data = await res.json()
      if (data?.errors && typeof data.errors === 'object') {
        const messages = Object.values(data.errors as Record<string, string[]>).flat()
        if (messages.length > 0) message = messages.join(' ')
      } else if (typeof data?.error === 'string') {
        message = data.error
      }
    } catch {
      // keep the generic message
    }
    throw new ApiError(res.status, message)
  }
  if (res.status === 204) return undefined as T
  return res.json() as Promise<T>
}

// The key is ignored on save; a new system's key comes from its name.
export function createGameSystem(system: GameSystem): Promise<GameSystem> {
  return send<GameSystem>('/api/admin/game-systems', 'POST', system)
}

export function updateGameSystem(key: string, system: GameSystem): Promise<GameSystem> {
  return send<GameSystem>(`/api/admin/game-systems/${encodeURIComponent(key)}`, 'PUT', system)
}

export function deleteGameSystem(key: string): Promise<void> {
  return send<void>(`/api/admin/game-systems/${encodeURIComponent(key)}`, 'DELETE')
}

export function getAdminSettings(): Promise<AdminSettings> {
  return send<AdminSettings>('/api/admin/settings', 'GET')
}

export function updateAdminSettings(changes: { registrationOpen: boolean; mcpEnabled?: boolean }): Promise<AdminSettings> {
  return send<AdminSettings>('/api/admin/settings', 'PUT', changes)
}

export function getInvites(): Promise<Invite[]> {
  return send<Invite[]>('/api/admin/invites', 'GET')
}

export function createInvite(input: CreateInviteInput): Promise<Invite> {
  return send<Invite>('/api/admin/invites', 'POST', input)
}

export function revokeInvite(id: string): Promise<void> {
  return send<void>(`/api/admin/invites/${id}`, 'DELETE')
}

// The shareable link for an invite, based on the current site origin.
export function inviteLink(token: string): string {
  return `${window.location.origin}${import.meta.env.BASE_URL}?invite=${token}`
}
