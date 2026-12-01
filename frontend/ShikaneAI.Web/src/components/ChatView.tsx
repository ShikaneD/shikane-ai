import { useEffect, useRef, useState } from 'react'
import ReactMarkdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import type { Msg } from '../api'
import { LogoMark } from './Logo'

const STARTERS = [
  'Explain a concept I keep getting stuck on',
  'Review or debug my code',
  'Help me draft or improve some writing',
  'Think through a decision with me',
]

interface Props {
  messages: Msg[]
  busy: boolean
  webSearchConfigured: boolean
  onSend: (text: string, useWebSearch: boolean) => void
  onStop: () => void
}

export default function ChatView({ messages, busy, webSearchConfigured, onSend, onStop }: Props) {
  const [text, setText] = useState('')
  const [useWebSearch, setUseWebSearch] = useState(false)
  const endRef = useRef<HTMLDivElement>(null)
  const taRef = useRef<HTMLTextAreaElement>(null)

  useEffect(() => { endRef.current?.scrollIntoView({ block: 'end' }) }, [messages])

  // Grow the input with its content (up to 160px), then scroll inside it.
  useEffect(() => {
    const el = taRef.current
    if (!el) return
    el.style.height = 'auto'
    el.style.height = Math.min(el.scrollHeight, 160) + 'px'
  }, [text])

  const submit = () => {
    const t = text.trim()
    if (!t || busy) return
    setText(''); onSend(t, useWebSearch)
  }

  return (
    <div className="flex h-full flex-col">
      <div className="flex-1 overflow-y-auto">
        {messages.length === 0 ? (
          <div className="mx-auto flex h-full max-w-2xl flex-col justify-center px-6 py-10">
            <LogoMark size={48} />
            <h1 className="mt-6 font-display text-4xl font-semibold leading-tight">Hello, I’m SHIKANE AI.</h1>
            <p className="mt-3 max-w-xl text-lg text-ink-soft">
              Your intelligent assistant, ready to help you think, create, solve problems and explore ideas.
            </p>
            <p className="mt-2 font-display text-sm text-patina-dark">Intelligence. Creativity. Possibility.</p>
            <ul className="mt-10 divide-y divide-rule border-y border-rule">
              {STARTERS.map(s => (
                <li key={s}>
                  <button onClick={() => onSend(s, false)} className="w-full py-3 text-left hover:text-patina-dark">{s}</button>
                </li>
              ))}
            </ul>
          </div>
        ) : (
          <div className="mx-auto max-w-3xl space-y-8 px-6 py-8">
            {messages.map(m => m.role === 'user' ? (
              <div key={m.id} className="flex justify-end">
                <p className="max-w-[85%] whitespace-pre-wrap break-words rounded-2xl bg-ink px-4 py-2.5 text-mist">{m.content}</p>
              </div>
            ) : (
              <div key={m.id} className="flex gap-3">
                <div className="mt-1 shrink-0"><LogoMark size={26} pulse={busy && !m.content && !m.error} /></div>
                <div className="min-w-0 flex-1">
                  <p className="font-display text-sm font-semibold">SHIKANE AI</p>
                  {m.error ? (
                    <p className="mt-1 text-bronze" role="alert">{m.content}</p>
                  ) : m.content ? (
                    <div className="md mt-1"><ReactMarkdown remarkPlugins={[remarkGfm]}>{m.content}</ReactMarkdown></div>
                  ) : (
                    <p className="mt-1 text-ink-soft" aria-live="polite">SHIKANE AI is thinking…</p>
                  )}
                </div>
              </div>
            ))}
            <div ref={endRef} />
          </div>
        )}
      </div>

      <div className="border-t border-rule bg-mist px-6 py-4">
        <div className="mx-auto max-w-3xl">
          <label className={`mb-2 inline-flex items-center gap-2 text-sm ${webSearchConfigured ? 'cursor-pointer' : 'cursor-not-allowed text-ink-soft'}`}>
            <input
              type="checkbox"
              checked={useWebSearch}
              disabled={!webSearchConfigured || busy}
              onChange={e => setUseWebSearch(e.target.checked)}
              className="accent-patina"
            />
            Search the web
          </label>
          {!webSearchConfigured && (
            <p className="mb-2 text-xs text-ink-soft">Unavailable until Tavily is configured on the API server.</p>
          )}
        </div>
        <div className="mx-auto flex max-w-3xl items-end gap-3">
          <textarea
            ref={taRef}
            value={text} rows={1} placeholder="Message SHIKANE AI"
            onChange={e => setText(e.target.value)}
            onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); submit() } }}
            className="max-h-40 min-h-[44px] flex-1 resize-none overflow-y-auto rounded-xl border border-rule bg-white px-4 py-2.5 outline-none focus:border-patina"
          />
          {busy ? (
            <button onClick={onStop} className="h-[44px] rounded-xl border border-ink px-5 text-sm font-medium hover:bg-mist-deep">Stop</button>
          ) : (
            <button onClick={submit} disabled={!text.trim()}
              className="h-[44px] rounded-xl bg-patina px-5 text-sm font-medium text-white hover:bg-patina-dark disabled:opacity-40">
              Send
            </button>
          )}
        </div>
        <p className="mx-auto mt-2 max-w-3xl text-xs text-ink-soft">
          Enter to send, Shift+Enter for a new line. SHIKANE AI can make mistakes, so check anything important.
        </p>
      </div>
    </div>
  )
}