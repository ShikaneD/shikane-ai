import { useCallback, useEffect, useRef, useState } from 'react'
import { api, streamChat, type Artifact, type Conv, type Msg, type Project } from './api'
import Sidebar from './components/Sidebar'
import ChatView from './components/ChatView'
import Settings from './components/Settings'
import ArtifactsView from './components/ArtifactsView'
import { LogoMark, Wordmark } from './components/Logo'

const uid = () => crypto.randomUUID()
const errorMessage = (error: unknown) => error instanceof Error ? error.message : 'Something went wrong.'

export default function App() {
  const [conversations, setConversations] = useState<Conv[]>([])
  const [projects, setProjects] = useState<Project[]>([])
  const [artifacts, setArtifacts] = useState<Artifact[]>([])
  const [activeId, setActiveId] = useState<string | null>(null)
  const [messages, setMessages] = useState<Msg[]>([])
  const [busy, setBusy] = useState(false)
  const [webSearchConfigured, setWebSearchConfigured] = useState(false)
  const [imageAnalysisAvailable, setImageAnalysisAvailable] = useState(false)
  const [view, setView] = useState<'chat' | 'settings' | 'artifacts'>('chat')
  const [selectedProjectId, setSelectedProjectId] = useState<string | null>(null)
  const [search, setSearch] = useState('')
  const [navigationError, setNavigationError] = useState('')
  const [artifactError, setArtifactError] = useState('')
  const [menu, setMenu] = useState(false)
  const abort = useRef<AbortController | null>(null)

  const refreshConversations = useCallback(async () => {
    try {
      setConversations(await api.conversations(search))
      setNavigationError('')
    } catch (error) {
      setNavigationError(errorMessage(error))
    }
  }, [search])
  const refreshProjects = useCallback(async () => {
    try {
      setProjects(await api.projects())
      setNavigationError('')
    } catch (error) {
      setNavigationError(errorMessage(error))
    }
  }, [])

  useEffect(() => {
    let cancelled = false
    const timer = window.setTimeout(async () => {
      try {
        const result = await api.conversations(search)
        if (!cancelled) {
          setConversations(result)
          setNavigationError('')
        }
      } catch (error) {
        if (!cancelled) setNavigationError(errorMessage(error))
      }
    }, search ? 200 : 0)
    return () => { cancelled = true; window.clearTimeout(timer) }
  }, [search])

  useEffect(() => { void refreshProjects() }, [refreshProjects])
  useEffect(() => {
    api.settings().then(s => {
      setWebSearchConfigured(s.webSearchConfigured)
      setImageAnalysisAvailable(Boolean(s.visionModel))
    }).catch(() => {
      setWebSearchConfigured(false)
      setImageAnalysisAvailable(false)
    })
  }, [])

  const newChat = () => { abort.current?.abort(); setActiveId(null); setMessages([]); setView('chat'); setMenu(false) }

  const open = async (id: string) => {
    abort.current?.abort()
    try {
      const c = await api.conversation(id)
      setActiveId(id); setMessages(c.messages); setSelectedProjectId(c.projectId); setView('chat'); setMenu(false)
      setNavigationError('')
    } catch (error) {
      setNavigationError(errorMessage(error))
    }
  }

  const remove = async (id: string) => {
    try {
      await api.remove(id)
      if (id === activeId) newChat()
      await refreshConversations()
    } catch (error) {
      setNavigationError(errorMessage(error))
    }
  }

  const send = async (text: string, useWebSearch: boolean, imageDataUrl: string | null = null) => {
    const message = text.trim() || (imageDataUrl ? 'Please describe and analyze this image.' : '')
    if (!message) return
    const reply: Msg = { id: uid(), role: 'assistant', content: '' }
    setMessages(m => [...m, { id: uid(), role: 'user', content: message, imageDataUrl }, reply])
    setBusy(true)
    const ctl = new AbortController(); abort.current = ctl
    const patch = (fn: (m: Msg) => Msg) => setMessages(ms => ms.map(m => (m.id === reply.id ? fn(m) : m)))

    try {
      await streamChat({
        conversationId: activeId,
        projectId: activeId ? null : selectedProjectId,
        message,
        useWebSearch,
        imageDataUrl,
      }, (type, data) => {
        if (type === 'meta') setActiveId(data.conversationId)
        else if (type === 'token') patch(m => ({ ...m, content: m.content + data.text }))
        else if (type === 'error') patch(m => ({ ...m, content: data.message, error: true }))
      }, ctl.signal)
    } catch (e: any) {
      if (e.name !== 'AbortError') patch(m => ({ ...m, content: e.message, error: true }))
    } finally {
      setBusy(false); void refreshConversations()
    }
  }

  const createProject = async (name: string) => {
    const project = await api.createProject(name)
    await refreshProjects()
    setSelectedProjectId(project.id)
    newChat()
  }

  useEffect(() => {
    if (view !== 'artifacts') return
    let cancelled = false
    api.artifacts().then(result => {
      if (!cancelled) { setArtifacts(result); setArtifactError('') }
    }).catch(error => {
      if (!cancelled) setArtifactError(errorMessage(error))
    })
    return () => { cancelled = true }
  }, [view])

  const sidebar = (
    <Sidebar conversations={conversations} projects={projects} activeId={activeId}
      selectedProjectId={selectedProjectId} view={view} search={search} error={navigationError}
      onNew={newChat} onOpen={open} onDelete={remove} onSearch={setSearch}
      onCreateProject={createProject}
      onPinConversation={async conversation => {
        try {
          await api.pinConversation(conversation.id, !conversation.isPinned)
          await refreshConversations()
        } catch (error) { setNavigationError(errorMessage(error)) }
      }}
      onPinProject={async project => {
        try {
          await api.pinProject(project.id, !project.isPinned)
          await refreshProjects()
        } catch (error) { setNavigationError(errorMessage(error)) }
      }}
      onMoveConversation={async (conversationId, projectId) => {
        try {
          await api.setConversationProject(conversationId, projectId)
          if (conversationId === activeId) setSelectedProjectId(projectId)
          await refreshConversations()
        } catch (error) { setNavigationError(errorMessage(error)) }
      }}
      onSelectProject={id => {
        setSelectedProjectId(id)
        const activeConversation = conversations.find(conversation => conversation.id === activeId)
        if (id !== null && activeConversation?.projectId !== id) {
          setActiveId(null)
          setMessages([])
        }
        setView('chat')
        setMenu(false)
      }}
      onArtifacts={() => { setView('artifacts'); setMenu(false) }}
      onSettings={() => { setView('settings'); setMenu(false) }} />
  )

  return (
    <div className="flex h-full">
      <div className="hidden md:block">{sidebar}</div>
      {menu && (
        <div className="fixed inset-0 z-20 flex md:hidden">
          {sidebar}
          <button className="flex-1 bg-ink/50" aria-label="Close menu" onClick={() => setMenu(false)} />
        </div>
      )}

      <main className="flex min-w-0 flex-1 flex-col">
        <header className="flex items-center gap-3 border-b border-rule px-4 py-3 md:hidden">
          <button onClick={() => setMenu(true)} aria-label="Open navigation menu"
            className="rounded-lg border border-rule p-2 hover:bg-white">
            <svg aria-hidden="true" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
              <path d="M4 6h16M4 12h16M4 18h16" />
            </svg>
          </button>
          <LogoMark size={24} /><Wordmark />
        </header>
        <div className={`min-h-0 flex-1 ${view === 'chat' ? 'overflow-hidden' : 'overflow-y-auto'}`}>
          {view === 'settings' ? <Settings /> : view === 'artifacts'
            ? <ArtifactsView artifacts={artifacts} error={artifactError} onOpenConversation={open} />
            : <ChatView activeId={activeId} messages={messages} busy={busy} webSearchConfigured={webSearchConfigured}
                imageAnalysisAvailable={imageAnalysisAvailable}
                onSend={send} onStop={() => abort.current?.abort()} />}
        </div>
      </main>
    </div>
  )
}
