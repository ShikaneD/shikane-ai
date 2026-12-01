export interface Conv { id: string; title: string; updatedAt: string; isPinned: boolean; projectId: string | null }
export interface Project { id: string; name: string; createdAt: string; isPinned: boolean }
export interface Artifact { id: string; conversationId: string; conversationTitle: string; content: string; createdAt: string }
export interface Msg { id: string; role: 'user' | 'assistant'; content: string; imageDataUrl?: string | null; error?: boolean }
export interface Settings {
  assistant: string; tagline: string; greeting: string
  provider: string; model: string; visionModel?: string; temperature: number; historyMessages: number; configured: boolean
  webSearchConfigured: boolean
}

async function json<T>(path: string, init?: RequestInit): Promise<T> {
  const r = await fetch(path, init)
  if (!r.ok) {
    const body: unknown = await r.json().catch(() => null)
    const message = typeof body === 'object' && body !== null && 'error' in body && typeof body.error === 'string'
      ? body.error
      : `Request failed (${r.status})`
    throw new Error(message)
  }
  return r.status === 204 ? (undefined as T) : r.json()
}

export const api = {
  settings: () => json<Settings>('/api/settings'),
  conversations: (query = '') => json<Conv[]>(`/api/conversations${query ? `?q=${encodeURIComponent(query)}` : ''}`),
  conversation: (id: string) => json<{ id: string; title: string; projectId: string | null; messages: Msg[] }>(`/api/conversations/${id}`),
  remove: (id: string) => json<void>(`/api/conversations/${id}`, { method: 'DELETE' }),
  projects: () => json<Project[]>('/api/projects'),
  createProject: (name: string) => json<Project>('/api/projects', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ name }) }),
  pinProject: (id: string, isPinned: boolean) => json<void>(`/api/projects/${id}/pin`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ isPinned }) }),
  pinConversation: (id: string, isPinned: boolean) => json<void>(`/api/conversations/${id}/pin`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ isPinned }) }),
  setConversationProject: (id: string, projectId: string | null) => json<void>(`/api/conversations/${id}/project`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ projectId }) }),
  artifacts: () => json<Artifact[]>('/api/artifacts'),
}

/** Reads SHIKANE AI's streamed reply (Server-Sent Events) and reports each event. */
export async function streamChat(
  body: { conversationId: string | null; projectId: string | null; message: string; useWebSearch: boolean; imageDataUrl?: string | null },
  on: (type: string, data: any) => void,
  signal: AbortSignal,
) {
  const res = await fetch('/api/chat', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body), signal,
  })
  if (!res.ok || !res.body) throw new Error('Could not reach SHIKANE AI. Check that the API is running.')

  const reader = res.body.getReader()
  const dec = new TextDecoder()
  let buf = ''
  for (;;) {
    const { done, value } = await reader.read()
    if (done) break
    buf += dec.decode(value, { stream: true })
    let i
    while ((i = buf.indexOf('\n\n')) >= 0) {
      const block = buf.slice(0, i); buf = buf.slice(i + 2)
      let type = 'message', data = ''
      for (const l of block.split('\n')) {
        if (l.startsWith('event:')) type = l.slice(6).trim()
        else if (l.startsWith('data:')) data += l.slice(5).trim()
      }
      if (data) on(type, JSON.parse(data))
    }
  }
}
