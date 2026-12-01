import { Children, isValidElement, useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import ReactMarkdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import hljs from 'highlight.js/lib/core'
import bash from 'highlight.js/lib/languages/bash'
import csharp from 'highlight.js/lib/languages/csharp'
import css from 'highlight.js/lib/languages/css'
import javascript from 'highlight.js/lib/languages/javascript'
import json from 'highlight.js/lib/languages/json'
import markdown from 'highlight.js/lib/languages/markdown'
import python from 'highlight.js/lib/languages/python'
import sql from 'highlight.js/lib/languages/sql'
import typescript from 'highlight.js/lib/languages/typescript'
import xml from 'highlight.js/lib/languages/xml'
import 'highlight.js/styles/github-dark.css'
import { api, type ArtifactDetails, type ArtifactDraft, type ArtifactVersion, type Project } from '../api'
import { downloadArtifactPdf } from '../artifactExport'

const CATEGORIES = [
  'Documents and reports',
  'Source code and programming scripts',
  'Business proposals and plans',
  'Research and analysis',
  'Video scripts and storyboards',
  'Image-generation prompts',
  'Creative writing',
  'Technical documentation',
  'Other',
]

for (const [name, language] of Object.entries({
  bash, csharp, css, javascript, json, markdown, python, sql, typescript, xml,
})) {
  if (!hljs.getLanguage(name)) hljs.registerLanguage(name, language)
}

interface Props {
  artifact: ArtifactDetails | null
  projects: Project[]
  onClose: () => void
  onOpenConversation: (id: string) => void
  onSaved: (artifact: ArtifactDetails) => void
}

const fromArtifact = (artifact: ArtifactDetails | null): ArtifactDraft => ({
  title: artifact?.title ?? '',
  content: artifact?.content ?? '',
  contentType: artifact?.contentType ?? 'markdown',
  category: artifact?.category ?? 'Other',
  language: artifact?.language ?? null,
  projectId: artifact?.projectId ?? null,
})

const serialize = (draft: ArtifactDraft) => JSON.stringify(draft)

export default function ArtifactEditor({ artifact: initialArtifact, projects, onClose, onOpenConversation, onSaved }: Props) {
  const [artifact, setArtifact] = useState(initialArtifact)
  const artifactRef = useRef(initialArtifact)
  const [draft, setDraft] = useState(() => fromArtifact(initialArtifact))
  const draftRef = useRef(draft)
  const initialFingerprint = serialize(draft)
  const [savedFingerprint, setSavedFingerprint] = useState(initialFingerprint)
  const savedFingerprintRef = useRef(initialFingerprint)
  const [saveState, setSaveState] = useState(initialArtifact ? 'Saved' : 'Not saved')
  const [error, setError] = useState('')
  const [versions, setVersions] = useState<ArtifactVersion[]>([])
  const [versionA, setVersionA] = useState('')
  const [versionB, setVersionB] = useState('')
  const [showCompare, setShowCompare] = useState(false)
  const [fullScreen, setFullScreen] = useState(false)
  const [previewMode, setPreviewMode] = useState(false)
  const [copied, setCopied] = useState(false)
  const [pdfBusy, setPdfBusy] = useState(false)
  const [pdfError, setPdfError] = useState('')
  const textareaRef = useRef<HTMLTextAreaElement>(null)
  const saveInFlight = useRef(false)
  const queuedSave = useRef<ArtifactDraft | null>(null)
  const dirty = serialize(draft) !== savedFingerprint

  useEffect(() => { draftRef.current = draft }, [draft])
  useEffect(() => { artifactRef.current = artifact }, [artifact])

  const refreshVersions = useCallback(async (id: string) => {
    try {
      const result = await api.artifactVersions(id)
      setVersions(result)
      setVersionA(current => current || String(result[0]?.versionNumber ?? ''))
      setVersionB(current => current || String(result[1]?.versionNumber ?? result[0]?.versionNumber ?? ''))
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not load version history.')
    }
  }, [])

  useEffect(() => {
    if (artifact?.id) void refreshVersions(artifact.id)
  }, [artifact?.id, refreshVersions])

  const saveDraft = useCallback(async (target: ArtifactDraft) => {
    if (saveInFlight.current) {
      queuedSave.current = target
      return
    }
    if (!target.title.trim()) {
      setError('Artifact title is required before saving.')
      return
    }
    saveInFlight.current = true
    setSaveState('Saving…')
    setError('')
    try {
      const current = artifactRef.current
      const saved = current
        ? await api.updateArtifact(current.id, target)
        : await api.createArtifact(target)
      artifactRef.current = saved
      setArtifact(saved)
      savedFingerprintRef.current = serialize(target)
      setSavedFingerprint(savedFingerprintRef.current)
      setSaveState('Saved')
      onSaved(saved)
      await refreshVersions(saved.id)
    } catch (reason) {
      setSaveState('Save failed')
      setError(reason instanceof Error ? reason.message : 'Could not save this artifact.')
    } finally {
      saveInFlight.current = false
      const queued = queuedSave.current
      queuedSave.current = null
      if (queued && serialize(queued) !== savedFingerprintRef.current)
        void saveDraft(queued)
    }
  }, [onSaved, refreshVersions])

  useEffect(() => {
    if (!artifact || !dirty) return
    const timer = window.setTimeout(() => { void saveDraft(draft) }, 1000)
    return () => window.clearTimeout(timer)
  }, [artifact, dirty, draft, saveDraft])

  const updateDraft = (changes: Partial<ArtifactDraft>) => {
    setDraft(current => ({ ...current, ...changes }))
    setSaveState(artifact ? 'Unsaved changes' : 'Not saved')
  }

  const insertMarkdown = (before: string, after = '') => {
    const textarea = textareaRef.current
    if (!textarea) return
    const start = textarea.selectionStart
    const end = textarea.selectionEnd
    const selected = draft.content.slice(start, end)
    const next = `${draft.content.slice(0, start)}${before}${selected}${after}${draft.content.slice(end)}`
    updateDraft({ content: next })
    requestAnimationFrame(() => {
      textarea.focus()
      const selectionStart = start + before.length
      textarea.setSelectionRange(selectionStart, selectionStart + selected.length)
    })
  }

  const copyContent = async () => {
    try {
      await navigator.clipboard.writeText(draft.content)
      setCopied(true)
      window.setTimeout(() => setCopied(false), 1500)
    } catch {
      setError('Clipboard access is unavailable in this browser.')
    }
  }

  const restore = async () => {
    const selected = Number(versionA)
    if (!artifact || !selected) return
    try {
      const restored = await api.restoreArtifactVersion(artifact.id, selected)
      artifactRef.current = restored
      setArtifact(restored)
      const nextDraft = fromArtifact(restored)
      setDraft(nextDraft)
      draftRef.current = nextDraft
      savedFingerprintRef.current = serialize(nextDraft)
      setSavedFingerprint(savedFingerprintRef.current)
      setSaveState('Restored and saved')
      setError('')
      onSaved(restored)
      await refreshVersions(restored.id)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not restore this version.')
    }
  }

  const exportPdf = async () => {
    setPdfBusy(true)
    setPdfError('')
    try { await downloadArtifactPdf(draft.title || 'artifact', draft.content) }
    catch (reason) { setPdfError(reason instanceof Error ? reason.message : 'Could not export a PDF.') }
    finally { setPdfBusy(false) }
  }

  const closeEditor = () => {
    if (dirty && !window.confirm('Discard unsaved changes?')) return
    onClose()
  }

  const previewContent = draft.contentType === 'code' && !draft.content.startsWith('```')
    ? `\`\`\`${draft.language ?? ''}\n${draft.content}\n\`\`\``
    : draft.content

  const renderMarkdown = (content: string) => (
    <div className="md artifact-preview">
      <ReactMarkdown remarkPlugins={[remarkGfm]} components={{
        pre: ({ children }) => {
          const child = Children.toArray(children)[0]
          const codeElement = isValidElement<{ className?: string; children?: ReactNode }>(child) ? child : null
          const code = String(codeElement?.props.children ?? '').replace(/\n$/, '')
          const language = codeElement?.props.className?.match(/language-([\w+#.-]+)/)?.[1]?.toLowerCase()
          const highlighted = language && hljs.getLanguage(language)
            ? hljs.highlight(code, { language }).value
            : hljs.highlightAuto(code).value
          const copyCode = async () => {
            try { await navigator.clipboard.writeText(code) }
            catch { setError('Clipboard access is unavailable in this browser.') }
          }
          return (
            <div className="group relative">
              <button type="button" onClick={() => void copyCode()}
                className="absolute right-2 top-2 rounded bg-white/10 px-2 py-1 text-xs text-white hover:bg-white/20">
                Copy code
              </button>
              <pre><code className="hljs" dangerouslySetInnerHTML={{ __html: highlighted }} /></pre>
            </div>
          )
        },
      }}>{content}</ReactMarkdown>
    </div>
  )

  return (
    <section className={fullScreen
      ? 'fixed inset-0 z-50 flex flex-col overflow-y-auto bg-mist p-4 md:p-8'
      : 'flex min-h-[70vh] flex-col rounded-2xl border border-rule bg-white p-4 shadow-sm md:p-6'}>
      <header className="mb-5 flex flex-wrap items-center justify-between gap-3 border-b border-rule pb-4">
        <div>
          <p className="text-xs font-semibold uppercase tracking-wide text-patina-dark">Artifact editor</p>
          <h2 className="mt-1 font-display text-xl font-semibold">{artifact ? 'Edit artifact' : 'Create artifact'}</h2>
        </div>
        <div className="flex items-center gap-2">
          <span className="text-xs text-ink-soft" aria-live="polite">{saveState}</span>
          <button type="button" onClick={() => setFullScreen(value => !value)}
            className="rounded-lg border border-rule px-3 py-2 text-sm hover:bg-mist">
            {fullScreen ? 'Exit full screen' : 'Full screen'}
          </button>
          <button type="button" onClick={closeEditor} className="rounded-lg border border-rule px-3 py-2 text-sm hover:bg-mist">
            Close
          </button>
        </div>
      </header>

      <div className="grid gap-3 md:grid-cols-2 lg:grid-cols-4">
        <label className="text-sm lg:col-span-2">
          <span className="mb-1 block font-medium">Title</span>
          <input value={draft.title} maxLength={200} onChange={event => updateDraft({ title: event.target.value })}
            className="w-full rounded-lg border border-rule px-3 py-2 outline-none focus:border-patina" />
        </label>
        <label className="text-sm">
          <span className="mb-1 block font-medium">Category</span>
          <select value={draft.category} onChange={event => updateDraft({
            category: event.target.value,
            ...(event.target.value === 'Source code and programming scripts' ? { contentType: 'code' as const } : {}),
          })} className="w-full rounded-lg border border-rule bg-white px-3 py-2">
            {CATEGORIES.map(category => <option key={category}>{category}</option>)}
          </select>
        </label>
        <label className="text-sm">
          <span className="mb-1 block font-medium">Project</span>
          <select value={draft.projectId ?? ''} onChange={event => updateDraft({ projectId: event.target.value || null })}
            className="w-full rounded-lg border border-rule bg-white px-3 py-2">
            <option value="">No project</option>
            {projects.map(project => <option key={project.id} value={project.id}>{project.name}</option>)}
          </select>
        </label>
      </div>

      <div className="mt-4 flex flex-wrap items-end gap-3">
        <label className="text-sm">
          <span className="mb-1 block font-medium">Content format</span>
          <select value={draft.contentType} onChange={event => updateDraft({ contentType: event.target.value as ArtifactDraft['contentType'] })}
            className="rounded-lg border border-rule bg-white px-3 py-2">
            <option value="markdown">Markdown</option>
            <option value="text">Plain text</option>
            <option value="code">Code</option>
          </select>
        </label>
        {draft.contentType === 'code' && (
          <label className="text-sm">
            <span className="mb-1 block font-medium">Language</span>
            <input value={draft.language ?? ''} onChange={event => updateDraft({ language: event.target.value || null })}
              placeholder="typescript" className="w-40 rounded-lg border border-rule px-3 py-2" />
          </label>
        )}
        {artifact?.conversationId && artifact.conversationTitle && (
          <div className="ml-auto text-sm text-ink-soft">
            Source conversation: <button type="button" onClick={() => {
              const conversationId = artifact?.conversationId
              if (!conversationId) return
              onClose()
              onOpenConversation(conversationId)
            }}
              className="text-patina-dark underline">{artifact.conversationTitle}</button>
          </div>
        )}
      </div>

      <div className="mt-4 flex flex-wrap items-center justify-between gap-2 border-b border-rule pb-2">
        <div className="flex gap-2">
          <button type="button" onClick={() => setPreviewMode(false)}
            className={`rounded-md px-3 py-1.5 text-sm ${!previewMode ? 'bg-ink text-white' : 'hover:bg-mist'}`}>Edit</button>
          <button type="button" onClick={() => setPreviewMode(true)}
            className={`rounded-md px-3 py-1.5 text-sm ${previewMode ? 'bg-ink text-white' : 'hover:bg-mist'}`}>Preview</button>
        </div>
        {!previewMode && draft.contentType === 'markdown' && (
          <div className="flex flex-wrap gap-1">
            {[
              ['Bold', '**', '**'], ['Italic', '*', '*'], ['Heading', '## ', ''],
              ['Code', '`', '`'], ['List', '- ', ''], ['Link', '[', '](https://)'],
            ].map(([label, before, after]) => (
              <button key={label} type="button" onClick={() => insertMarkdown(before, after)}
                className="rounded-md border border-rule px-2 py-1 text-xs hover:bg-mist">{label}</button>
            ))}
          </div>
        )}
        <div className="flex gap-2">
          <button type="button" onClick={() => void copyContent()}
            className="rounded-md border border-rule px-2.5 py-1.5 text-xs hover:bg-mist">{copied ? 'Copied' : 'Copy content'}</button>
          <button type="button" onClick={() => void saveDraft(draft)}
            className="rounded-md bg-patina px-3 py-1.5 text-xs font-medium text-white hover:bg-patina-dark">Save</button>
        </div>
      </div>

      <div className="min-h-72 flex-1 py-4">
        {previewMode
          ? draft.contentType === 'text'
            ? <pre className="whitespace-pre-wrap break-words font-sans leading-relaxed">{draft.content}</pre>
            : renderMarkdown(previewContent)
          : <textarea ref={textareaRef} value={draft.content} maxLength={1_000_000}
              onChange={event => updateDraft({ content: event.target.value })}
              spellCheck={draft.contentType !== 'code'}
              placeholder={draft.contentType === 'code' ? 'Write or paste source code…' : 'Write in Markdown or plain text…'}
              className="min-h-[22rem] w-full resize-y rounded-xl border border-rule bg-white p-4 font-mono text-sm leading-relaxed outline-none focus:border-patina" />}
      </div>

      {artifact && (
        <section className="border-t border-rule pt-4">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <h3 className="font-display font-semibold">Version history</h3>
              <p className="mt-1 text-xs text-ink-soft">Only changed saves create versions.</p>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              <label className="text-xs">Restore
                <select value={versionA} onChange={event => setVersionA(event.target.value)}
                  className="ml-1 rounded border border-rule bg-white px-2 py-1">
                  {versions.map(version => <option key={version.id} value={version.versionNumber}>v{version.versionNumber}</option>)}
                </select>
              </label>
              <button type="button" disabled={!versionA} onClick={() => void restore()}
                className="rounded-md border border-rule px-2.5 py-1.5 text-xs hover:bg-mist disabled:opacity-40">Restore version</button>
              <button type="button" onClick={() => setShowCompare(value => !value)}
                className="rounded-md border border-rule px-2.5 py-1.5 text-xs hover:bg-mist">
                {showCompare ? 'Hide comparison' : 'Compare versions'}
              </button>
            </div>
          </div>
          {showCompare && versions.length > 0 && (
            <div className="mt-3">
              <div className="mb-2 flex gap-2 text-xs">
                <label>Version A
                  <select value={versionA} onChange={event => setVersionA(event.target.value)}
                    className="ml-1 rounded border border-rule bg-white px-2 py-1">
                    {versions.map(version => <option key={version.id} value={version.versionNumber}>v{version.versionNumber}</option>)}
                  </select>
                </label>
                <label>Version B
                  <select value={versionB} onChange={event => setVersionB(event.target.value)}
                    className="ml-1 rounded border border-rule bg-white px-2 py-1">
                    {versions.map(version => <option key={version.id} value={version.versionNumber}>v{version.versionNumber}</option>)}
                  </select>
                </label>
              </div>
              <div className="grid gap-3 md:grid-cols-2">
                {[versionA, versionB].map((number, index) => {
                  const version = versions.find(item => item.versionNumber === Number(number))
                  return <div key={`${index}-${number}`} className="min-w-0 rounded-lg border border-rule p-3">
                    <p className="mb-2 text-xs font-semibold">v{number} · {version ? new Date(version.createdAt).toLocaleString() : ''}</p>
                    <pre className="max-h-64 overflow-auto whitespace-pre-wrap break-words text-xs">{version?.content ?? ''}</pre>
                  </div>
                })}
              </div>
            </div>
          )}
        </section>
      )}

      {artifact && (
        <div className="mt-4 flex flex-wrap justify-end gap-2 border-t border-rule pt-4">
          {draft.contentType === 'code'
            ? <a href={`/api/artifacts/${artifact.id}/export?format=code`} download
                className="rounded-lg border border-rule px-3 py-2 text-sm hover:bg-mist">Download source</a>
            : <>
              <a href={`/api/artifacts/${artifact.id}/export?format=md`} download
                className="rounded-lg border border-rule px-3 py-2 text-sm hover:bg-mist">Download Markdown</a>
              <a href={`/api/artifacts/${artifact.id}/export?format=txt`} download
                className="rounded-lg border border-rule px-3 py-2 text-sm hover:bg-mist">Download TXT</a>
              <button type="button" disabled={pdfBusy} onClick={() => void exportPdf()}
                className="rounded-lg border border-rule px-3 py-2 text-sm hover:bg-mist disabled:opacity-50">
                {pdfBusy ? 'Creating PDF…' : 'Download PDF'}
              </button>
            </>}
          {pdfError && <p className="w-full text-right text-sm text-bronze" role="alert">{pdfError}</p>}
        </div>
      )}
      {error && <p className="mt-3 text-sm text-bronze" role="alert">{error}</p>}
    </section>
  )
}
