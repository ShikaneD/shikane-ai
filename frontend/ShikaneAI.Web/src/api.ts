export interface Conv { id: string; title: string; updatedAt: string }
export interface Msg { id: string; role: 'user' | 'assistant'; content: string; error?: boolean }
export interface Settings {
  assistant: string; tagline: string; greeting: string
  provider: string; model: string; temperature: number; historyMessages: number; configured: boolean
  webSearchConfigured: boolean
}

async function json<T>(path: string, init?: RequestInit): Promise<T> {
  const r = await fetch(path, init)
  if (!r.ok) throw new Error(`Request failed (${r.status})`)
  return r.status === 204 ? (undefined as T) : r.json()
}

export const api = {
  settings: () => json<Settings>('/api/settings'),
  conversations: () => json<Conv[]>('/api/conversations'),
  conversation: (id: string) => json<{ id: string; title: string; messages: Msg[] }>(`/api/conversations/${id}`),
  remove: (id: string) => json<void>(`/api/conversations/${id}`, { method: 'DELETE' }),
}

/** Reads SHIKANE AI's streamed reply (Server-Sent Events) and reports each event. */
export async function streamChat(
  body: { conversationId: string | null; message: string; useWebSearch: boolean },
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
