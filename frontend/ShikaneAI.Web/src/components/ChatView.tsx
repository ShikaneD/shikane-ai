import { useEffect, useRef, useState } from 'react'
import ReactMarkdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import { api, type Artifact, type Msg } from '../api'
import { readImageFile } from '../imageUtils'
import { LogoMark } from './Logo'

const STARTERS = [
  'Explain a concept I keep getting stuck on',
  'Review or debug my code',
  'Help me draft or improve some writing',
  'Think through a decision with me',
]

interface Props {
  activeId: string | null
  messages: Msg[]
  busy: boolean
  webSearchConfigured: boolean
  imageAnalysisAvailable: boolean
  selectedArtifactIds: string[]
  onSend: (text: string, useWebSearch: boolean, imageDataUrl?: string | null, artifactIds?: string[]) => void
  onToggleArtifact: (artifactId: string) => void
  onSaveArtifact: (messageId: string, content?: string) => Promise<void>
  onStop: () => void
}

export default function ChatView({
  activeId, messages, busy, webSearchConfigured, imageAnalysisAvailable,
  selectedArtifactIds, onSend, onToggleArtifact, onSaveArtifact, onStop,
}: Props) {
  const [text, setText] = useState('')
  const [imageDataUrl, setImageDataUrl] = useState<string | null>(null)
  const [imageError, setImageError] = useState('')
  const [useWebSearch, setUseWebSearch] = useState(false)
  const [artifactChoices, setArtifactChoices] = useState<Artifact[]>([])
  const [showArtifactPicker, setShowArtifactPicker] = useState(false)
  const [artifactPickerLoading, setArtifactPickerLoading] = useState(false)
  const [artifactError, setArtifactError] = useState('')
  const [savingMessageId, setSavingMessageId] = useState<string | null>(null)
  const [savedMessageIds, setSavedMessageIds] = useState<string[]>([])
  const endRef = useRef<HTMLDivElement>(null)
  const taRef = useRef<HTMLTextAreaElement>(null)
  const fileRef = useRef<HTMLInputElement>(null)

  useEffect(() => {
    setImageDataUrl(null)
    setImageError('')
  }, [activeId])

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
    if ((!t && !imageDataUrl) || busy) return
    if (imageDataUrl && !imageAnalysisAvailable) {
      setImageError('Image analysis is not available on the current API. Update and restart the API server, then try again.')
      return
    }
    setText('')
    onSend(t, useWebSearch && Boolean(t), imageDataUrl, selectedArtifactIds)
    setImageDataUrl(null)
    setImageError('')
  }

  const attachImage = (file: File) => {
    setImageError('')
    setImageDataUrl(null)
    void readImageFile(file)
      .then(setImageDataUrl)
      .catch(error => setImageError(error instanceof Error ? error.message : 'Could not read the selected image.'))
  }

  const toggleArtifactPicker = async () => {
    setShowArtifactPicker(value => !value)
    if (artifactChoices.length > 0) return
    setArtifactPickerLoading(true)
    setArtifactError('')
    try { setArtifactChoices(await api.artifacts()) }
    catch (error) { setArtifactError(error instanceof Error ? error.message : 'Could not load artifacts.') }
    finally { setArtifactPickerLoading(false) }
  }

  const saveResponse = async (message: Msg) => {
    const messageId = message.serverId ?? message.id
    const selection = window.getSelection()
    const selected = selection?.toString().trim()
    const selectedContainer = selection?.anchorNode?.parentElement?.closest('[data-assistant-message]')
    const content = selected && selectedContainer?.getAttribute('data-assistant-message') === message.id
      ? selected
      : undefined
    setSavingMessageId(message.id)
    setArtifactError('')
    try {
      await onSaveArtifact(messageId, content)
      setSavedMessageIds(current => [...new Set([...current, messageId])])
    } catch (error) {
      setArtifactError(error instanceof Error ? error.message : 'Could not save this response.')
    } finally {
      setSavingMessageId(null)
    }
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
                <div className="max-w-[85%] space-y-2 break-words rounded-2xl bg-ink px-4 py-2.5 text-mist">
                  {m.imageDataUrl && <img src={m.imageDataUrl} alt="Uploaded image" className="max-h-80 rounded-lg object-contain" />}
                  {m.content && <p className="whitespace-pre-wrap">{m.content}</p>}
                </div>
              </div>
            ) : (
              <div key={m.id} className="flex gap-3">
                <div className="mt-1 shrink-0"><LogoMark size={26} pulse={busy && !m.content && !m.error} /></div>
                <div className="min-w-0 flex-1">
                  <p className="font-display text-sm font-semibold">SHIKANE AI</p>
                  {m.error ? (
                    <p className="mt-1 text-bronze" role="alert">{m.content}</p>
                  ) : m.content ? (
                    <div data-assistant-message={m.id} className="md mt-1">
                      <ReactMarkdown remarkPlugins={[remarkGfm]}>{m.content}</ReactMarkdown>
                    </div>
                  ) : (
                    <p className="mt-1 text-ink-soft" aria-live="polite">SHIKANE AI is thinking…</p>
                  )}
                  {m.persisted && m.content && !m.error && (
                    <button type="button" onMouseDown={event => event.preventDefault()} onClick={() => void saveResponse(m)}
                      disabled={savingMessageId === m.id || savedMessageIds.includes(m.serverId ?? m.id)}
                      className="mt-2 rounded-md border border-rule px-2.5 py-1 text-xs text-ink-soft hover:bg-white disabled:opacity-50">
                      {savingMessageId === m.id ? 'Saving…'
                        : savedMessageIds.includes(m.serverId ?? m.id) ? 'Saved as artifact' : 'Save as artifact'}
                    </button>
                  )}
                </div>
              </div>
            ))}
            <div ref={endRef} />
          </div>
        )}
      </div>

      <div className="border-t border-rule bg-mist px-6 py-4">
        {imageDataUrl && (
          <div className="mx-auto mb-3 flex max-w-3xl items-center gap-3 rounded-lg border border-rule bg-white p-2">
            <img src={imageDataUrl} alt="Image ready to send" className="h-16 w-16 rounded object-cover" />
            <span className="flex-1 text-sm text-ink-soft">Image attached</span>
            <button type="button" onClick={() => { setImageDataUrl(null); setImageError('') }} disabled={busy}
              className="rounded px-2 py-1 text-sm text-ink-soft hover:bg-mist disabled:opacity-40">
              Remove
            </button>
          </div>
        )}
        {imageError && <p className="mx-auto mb-2 max-w-3xl text-sm text-bronze" role="alert">{imageError}</p>}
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
        <div className="mx-auto mb-2 max-w-3xl">
          <button type="button" onClick={() => void toggleArtifactPicker()}
            className="rounded-md border border-rule px-3 py-1.5 text-xs hover:bg-white">
            {selectedArtifactIds.length ? `Attached artifacts (${selectedArtifactIds.length}/3)` : 'Attach artifact'}
          </button>
          {selectedArtifactIds.length > 0 && (
            <p className="mt-1 text-xs text-ink-soft">Attached content is included as untrusted reference context for this conversation.</p>
          )}
          {showArtifactPicker && (
            <div className="mt-2 max-h-56 overflow-y-auto rounded-lg border border-rule bg-white p-3 shadow-sm">
              <p className="mb-2 text-xs font-medium">Choose up to 3 saved artifacts</p>
              {artifactPickerLoading ? <p className="text-xs text-ink-soft">Loading artifacts…</p>
                : artifactChoices.length === 0 ? <p className="text-xs text-ink-soft">No saved artifacts yet.</p>
                : <div className="space-y-2">
                  {artifactChoices.map(artifact => {
                    const checked = selectedArtifactIds.includes(artifact.id)
                    return (
                      <label key={artifact.id} className="flex items-start gap-2 text-sm">
                        <input type="checkbox" checked={checked} disabled={!checked && selectedArtifactIds.length >= 3}
                          onChange={() => onToggleArtifact(artifact.id)} className="mt-1 accent-patina" />
                        <span className="min-w-0">
                          <span className="block truncate font-medium">{artifact.title}</span>
                          <span className="block text-xs text-ink-soft">{artifact.category}</span>
                        </span>
                      </label>
                    )
                  })}
                </div>}
              {artifactError && <p className="mt-2 text-xs text-bronze" role="alert">{artifactError}</p>}
            </div>
          )}
        </div>
        {artifactError && !showArtifactPicker && <p className="mx-auto mb-2 max-w-3xl text-sm text-bronze" role="alert">{artifactError}</p>}
        <div className="mx-auto flex max-w-3xl items-end gap-3">
          <input
            ref={fileRef}
            type="file"
            accept="image/jpeg,image/png,image/webp"
            className="sr-only"
            aria-label="Upload an image"
            disabled={busy}
            onChange={event => {
              const file = event.target.files?.[0]
              event.target.value = ''
              if (file) attachImage(file)
            }}
          />
          <button type="button" onClick={() => fileRef.current?.click()} disabled={busy}
            className="h-[44px] shrink-0 rounded-xl border border-rule px-3 text-sm hover:bg-white disabled:opacity-40">
            Add image
          </button>
          <textarea
            ref={taRef}
            value={text} rows={1} placeholder="Message SHIKANE AI"
            onChange={e => setText(e.target.value)}
            onPaste={event => {
              if (busy) return
              const imageItem = Array.from(event.clipboardData.items)
                .find(item => item.kind === 'file' && item.type.startsWith('image/'))
              const file = imageItem?.getAsFile()
              if (!file) return
              event.preventDefault()
              attachImage(file)
            }}
            onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); submit() } }}
            className="max-h-40 min-h-[44px] flex-1 resize-none overflow-y-auto rounded-xl border border-rule bg-white px-4 py-2.5 outline-none focus:border-patina"
          />
          {busy ? (
            <button onClick={onStop} className="h-[44px] rounded-xl border border-ink px-5 text-sm font-medium hover:bg-mist-deep">Stop</button>
          ) : (
            <button onClick={submit} disabled={!text.trim() && !imageDataUrl}
              className="h-[44px] rounded-xl bg-patina px-5 text-sm font-medium text-white hover:bg-patina-dark disabled:opacity-40">
              Send
            </button>
          )}
        </div>
        <p className="mx-auto mt-2 max-w-3xl text-xs text-ink-soft">
          Attach or paste one JPEG, PNG, or WebP image (up to 10 MB) and ask a question, or send it for analysis. Enter to send, Shift+Enter for a new line.
        </p>
      </div>
    </div>
  )
}