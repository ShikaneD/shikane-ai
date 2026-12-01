export interface Conv { id: string; title: string; updatedAt: string; isPinned: boolean; projectId: string | null }
export interface Project { id: string; name: string; createdAt: string; isPinned: boolean }
export interface Artifact {
  id: string
  title: string
  contentPreview: string
  contentType: 'markdown' | 'text' | 'code'
  category: string
  language: string | null
  projectId: string | null
  projectName: string | null
  conversationId: string | null
  conversationTitle: string | null
  isPinned: boolean
  isFavourite: boolean
  createdAt: string
  updatedAt: string
}
export interface ArtifactDetails extends Omit<Artifact, 'contentPreview'> {
  content: string
  sourceMessageId: string | null
}
export interface ArtifactVersion {
  id: string
  versionNumber: number
  title: string
  content: string
  contentType: 'markdown' | 'text' | 'code'
  category: string
  language: string | null
  projectId: string | null
  createdAt: string
}
export interface ArtifactResponse {
  messageId: string
  conversationId: string
  conversationTitle: string
  contentPreview: string
  createdAt: string
  hasSavedArtifact: boolean
}
export interface ArtifactDraft {
  title: string
  content: string
  contentType: 'markdown' | 'text' | 'code'
  category: string
  language: string | null
  projectId: string | null
}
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
  id: string
  prompt: string
  style: string
  aspectRatio: string
  resolution: string
  durationSeconds: number
  width: number
  height: number
  seed: number
  status: 'Queued' | 'Processing' | 'Completed' | 'Failed'
  error: string | null
  createdAt: string
  updatedAt: string
  fileUrl: string | null
}
export interface CreateVideoRequest {
  prompt: string
  style: string
  aspectRatio: string
  resolution: string
  durationSeconds: number
  seed: number
  imageDataUrl: string | null
  allowPublicSpace: boolean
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
  conversation: (id: string) => json<{ id: string; title: string; projectId: string | null; artifactIds: string[]; messages: Msg[] }>(`/api/conversations/${id}`),
  remove: (id: string) => json<void>(`/api/conversations/${id}`, { method: 'DELETE' }),
  projects: () => json<Project[]>('/api/projects'),
  createProject: (name: string) => json<Project>('/api/projects', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ name }) }),
  pinProject: (id: string, isPinned: boolean) => json<void>(`/api/projects/${id}/pin`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ isPinned }) }),
  pinConversation: (id: string, isPinned: boolean) => json<void>(`/api/conversations/${id}/pin`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ isPinned }) }),
  setConversationProject: (id: string, projectId: string | null) => json<void>(`/api/conversations/${id}/project`, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ projectId }) }),
  artifacts: (filters: { q?: string; category?: string; projectId?: string; sortBy?: string; pinned?: boolean; favourites?: boolean } = {}) => {
    const query = new URLSearchParams()
    Object.entries(filters).forEach(([key, value]) => {
      if (value !== undefined && value !== '') query.set(key, String(value))
    })
    return json<Artifact[]>(`/api/artifacts${query.size ? `?${query}` : ''}`)
  },
  artifact: (id: string) => json<ArtifactDetails>(`/api/artifacts/${id}`),
  artifactResponses: (q = '', projectId?: string | null) => {
    const query = new URLSearchParams()
    if (q) query.set('q', q)
    if (projectId) query.set('projectId', projectId)
    return json<ArtifactResponse[]>(`/api/artifacts/responses${query.size ? `?${query}` : ''}`)
  },
  createArtifact: (draft: ArtifactDraft) => json<ArtifactDetails>('/api/artifacts', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(draft),
  }),
  createArtifactFromMessage: (messageId: string, content?: string) => json<ArtifactDetails>(`/api/artifacts/from-message/${messageId}`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ content }),
  }),
  updateArtifact: (id: string, draft: ArtifactDraft) => json<ArtifactDetails>(`/api/artifacts/${id}`, {
    method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(draft),
  }),
  setArtifactFlags: (id: string, isPinned: boolean, isFavourite: boolean) => json<ArtifactDetails>(`/api/artifacts/${id}/flags`, {
    method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ isPinned, isFavourite }),
  }),
  duplicateArtifact: (id: string) => json<ArtifactDetails>(`/api/artifacts/${id}/duplicate`, { method: 'POST' }),
  removeArtifact: (id: string) => json<void>(`/api/artifacts/${id}`, { method: 'DELETE' }),
  artifactVersions: (id: string) => json<ArtifactVersion[]>(`/api/artifacts/${id}/versions`),
  restoreArtifactVersion: (id: string, versionNumber: number) => json<ArtifactDetails>(`/api/artifacts/${id}/versions/${versionNumber}/restore`, { method: 'POST' }),
  attachArtifact: (conversationId: string, artifactId: string) => json<void>(`/api/conversations/${conversationId}/artifacts/${artifactId}`, { method: 'PUT' }),
  detachArtifact: (conversationId: string, artifactId: string) => json<void>(`/api/conversations/${conversationId}/artifacts/${artifactId}`, { method: 'DELETE' }),
  videos: () => json<VideoJob[]>('/api/videos'),
  createVideo: (request: CreateVideoRequest) => json<VideoJob>('/api/videos', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(request),
  }),
  removeVideo: (id: string) => json<void>(`/api/videos/${id}`, { method: 'DELETE' }),
}

/** Reads SHIKANE AI's streamed reply (Server-Sent Events) and reports each event. */
export async function streamChat(
  body: { conversationId: string | null; projectId: string | null; message: string; useWebSearch: boolean; imageDataUrl?: string | null; artifactIds?: string[] },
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
