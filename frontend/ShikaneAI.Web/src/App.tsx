import { useCallback, useEffect, useRef, useState } from 'react'
import { api, streamChat, type Conv, type Msg } from './api'
import Sidebar from './components/Sidebar'
import ChatView from './components/ChatView'
import Settings from './components/Settings'
import { LogoMark, Wordmark } from './components/Logo'

const uid = () => crypto.randomUUID()

export default function App() {
  const [conversations, setConversations] = useState<Conv[]>([])
  const [activeId, setActiveId] = useState<string | null>(null)
  const [messages, setMessages] = useState<Msg[]>([])
  const [busy, setBusy] = useState(false)
  const [webSearchConfigured, setWebSearchConfigured] = useState(false)
  const [view, setView] = useState<'chat' | 'settings'>('chat')
  const [menu, setMenu] = useState(false)
  const abort = useRef<AbortController | null>(null)

  const refresh = useCallback(() => api.conversations().then(setConversations).catch(() => {}), [])
  useEffect(() => { refresh() }, [refresh])
  useEffect(() => { api.settings().then(s => setWebSearchConfigured(s.webSearchConfigured)).catch(() => setWebSearchConfigured(false)) }, [])

  const newChat = () => { abort.current?.abort(); setActiveId(null); setMessages([]); setView('chat'); setMenu(false) }

  const open = async (id: string) => {
    abort.current?.abort()
    const c = await api.conversation(id)
    setActiveId(id); setMessages(c.messages); setView('chat'); setMenu(false)
  }

  const remove = async (id: string) => {
    await api.remove(id)
    if (id === activeId) newChat()
    refresh()
  }

  const send = async (text: string, useWebSearch: boolean) => {
    const reply: Msg = { id: uid(), role: 'assistant', content: '' }
    setMessages(m => [...m, { id: uid(), role: 'user', content: text }, reply])
    setBusy(true)
    const ctl = new AbortController(); abort.current = ctl
    const patch = (fn: (m: Msg) => Msg) => setMessages(ms => ms.map(m => (m.id === reply.id ? fn(m) : m)))

    try {
      await streamChat({ conversationId: activeId, message: text, useWebSearch }, (type, data) => {
        if (type === 'meta') setActiveId(data.conversationId)
        else if (type === 'token') patch(m => ({ ...m, content: m.content + data.text }))
        else if (type === 'error') patch(m => ({ ...m, content: data.message, error: true }))
      }, ctl.signal)
    } catch (e: any) {
      if (e.name !== 'AbortError') patch(m => ({ ...m, content: e.message, error: true }))
    } finally {
      setBusy(false); refresh()
    }
  }

  const sidebar = (
    <Sidebar conversations={conversations} activeId={activeId} view={view}
      onNew={newChat} onOpen={open} onDelete={remove} onSettings={() => { setView('settings'); setMenu(false) }} />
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
          <button onClick={() => setMenu(true)} className="rounded-lg border border-rule px-3 py-1.5 text-sm">Menu</button>
          <LogoMark size={24} /><Wordmark />
        </header>
        <div className={`min-h-0 flex-1 ${view === 'chat' ? 'overflow-hidden' : 'overflow-y-auto'}`}>
          {view === 'settings'
            ? <Settings />
            : <ChatView messages={messages} busy={busy} webSearchConfigured={webSearchConfigured}
                onSend={send} onStop={() => abort.current?.abort()} />}
        </div>
      </main>
    </div>
  )
}
