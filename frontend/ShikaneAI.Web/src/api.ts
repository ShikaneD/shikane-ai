export interface Conv { id: string; title: string; updatedAt: string; isPinned: boolean; projectId: string | null }
export interface Project { id: string; name: string; createdAt: string; isPinned: boolean }
export interface Msg {
  id: string
  serverId?: string
  persisted?: boolean
  role: 'user' | 'assistant'
  content: string
  imageDataUrl?: string | null
  error?: boolean
}
export interface Settings {
  assistant: string; tagline: string; greeting: string
  provider: string; model: string; visionModel?: string; temperature: number; historyMessages: number; configured: boolean
  webSearchConfigured: boolean
}
export interface VideoJob {
  jobId: string
  prompt: string
  style: string
  aspectRatio: string
  resolution: string
  durationSeconds: number
  width: number
  height: number
  seed: number
  narrationEnabled: boolean
  subtitlesEnabled: boolean
  status: 'Queued' | 'Processing' | 'Cancelling' | 'Completed' | 'Failed' | 'Cancelled' | 'Expired'
  progress: number
  currentStage: string
  error: string | null
  createdAt: string
  updatedAt: string
  videoId: string | null
  playbackUrl: string | null
  quota: VideoQuota
}
export interface VideoQuota {
  dailyLimit: number
  videosGenerated: number
  remainingVideos: number
  resetAt: string
}
export interface VideoHistory {
  jobs: VideoJob[]
  quota: VideoQuota
}
export interface VideoCapabilities {
  programmaticAnimationAvailable: boolean
  genuineAiVideoAvailable: boolean
  providerName: string | null
  model: string | null
  genuineAiVideoUnavailableReason: string
}
export interface AuthenticatedUser {
  id: string
  email: string | null
}
export interface CreateVideoRequest {
  prompt: string
  generationMode: 'programmatic' | 'ai-video'
  style: string
  aspectRatio: string
  resolution: string
  durationSeconds: number
  seed: number
  imageDataUrl: string | null
  narrationEnabled: boolean
  subtitlesEnabled: boolean
}

async function json<T>(path: string, init?: RequestInit): Promise<T> {
  const r = await fetch(path, { ...init, credentials: 'include' })
  if (!r.ok) {
    if (r.status === 401 && !path.startsWith('/api/auth/'))
      window.dispatchEvent(new Event('shikane:unauthorized'))
    const body: unknown = await r.json().catch(() => null)
    let message = `Request failed (${r.status})`
    if (typeof body === 'object' && body !== null) {
      if ('error' in body && typeof body.error === 'string') message = body.error
      else if ('errors' in body && typeof body.errors === 'object' && body.errors !== null) {
        message = Object.values(body.errors).flatMap(value => Array.isArray(value) ? value : [])
          .filter((value): value is string => typeof value === 'string').join(' ')
          || ('title' in body && typeof body.title === 'string' ? body.title : message)
      } else if ('title' in body && typeof body.title === 'string') message = body.title
    }
    throw new Error(message)
  }
  if (r.status === 204) return undefined as T
  const text = await r.text()
  return text ? JSON.parse(text) as T : undefined as T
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
  currentUser: () => json<AuthenticatedUser>('/api/auth/me'),
  register: (email: string, password: string) => json<void>('/api/auth/register', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }),
  }),
  signIn: (email: string, password: string) => json<void>('/api/auth/login?useCookies=true', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email, password }),
  }),
  signOut: () => json<void>('/api/auth/logout', { method: 'POST' }),
  videoCapabilities: () => json<VideoCapabilities>('/api/video/capabilities'),
  videoHistory: () => json<VideoHistory>('/api/video/history'),
  createVideo: (request: CreateVideoRequest) => json<VideoJob>('/api/video/generate', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(request),
  }),
  videoJob: (id: string) => json<VideoJob>(`/api/video/jobs/${id}`),
  removeVideo: (id: string) => json<void>(`/api/video/${id}`, { method: 'DELETE' }),
  removeVideoJob: (id: string) => json<void>(`/api/video/jobs/${id}`, { method: 'DELETE' }),
}

/** Reads SHIKANE AI's streamed reply (Server-Sent Events) and reports each event. */
export async function streamChat(
  body: { conversationId: string | null; projectId: string | null; message: string; useWebSearch: boolean; imageDataUrl?: string | null },
  on: (type: string, data: any) => void,
  signal: AbortSignal,
) {
  const res = await fetch('/api/chat', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body), signal,
    credentials: 'include',
  })
  if (res.status === 401) {
    window.dispatchEvent(new Event('shikane:unauthorized'))
    throw new Error('Your session has expired. Sign in again to continue.')
  }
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
