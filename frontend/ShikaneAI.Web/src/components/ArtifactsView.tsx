import { useCallback, useEffect, useMemo, useState } from 'react'
import { api, type Artifact, type ArtifactDetails, type Project } from '../api'
import { downloadArtifactPdf } from '../artifactExport'
import ArtifactEditor from './ArtifactEditor'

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

interface Props {
  projects: Project[]
  onOpenConversation: (id: string) => void
}

const preview = (value: string) => value.length > 200 ? `${value.slice(0, 200)}…` : value

export default function ArtifactsView({ projects, onOpenConversation }: Props) {
  const [artifacts, setArtifacts] = useState<Artifact[]>([])
  const [responses, setResponses] = useState<Awaited<ReturnType<typeof api.artifactResponses>>>([])
  const [search, setSearch] = useState('')
  const [category, setCategory] = useState('')
  const [projectId, setProjectId] = useState('')
  const [sortBy, setSortBy] = useState('updatedAt')
  const [tab, setTab] = useState<'all' | 'pinned' | 'favourites'>('all')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [editorOpen, setEditorOpen] = useState(false)
  const [editingArtifact, setEditingArtifact] = useState<ArtifactDetails | null>(null)

  const refresh = useCallback(async () => {
    setLoading(true)
    try {
      const filters = {
        q: search || undefined,
        category: category || undefined,
        projectId: projectId || undefined,
        sortBy,
        pinned: tab === 'pinned' ? true : undefined,
        favourites: tab === 'favourites' ? true : undefined,
      }
      const [saved, candidates] = await Promise.all([
        api.artifacts(filters),
        api.artifactResponses(search, projectId || undefined),
      ])
      setArtifacts(saved)
      setResponses(candidates)
      setError('')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not load artifacts.')
    } finally {
      setLoading(false)
    }
  }, [category, projectId, search, sortBy, tab])

  useEffect(() => { void refresh() }, [refresh])

  const recent = useMemo(() => artifacts
    .filter(artifact => !artifact.isPinned)
    .slice()
    .sort((a, b) => Date.parse(b.updatedAt) - Date.parse(a.updatedAt))
    .slice(0, 4), [artifacts])
  const pinned = artifacts.filter(artifact => artifact.isPinned)

  const openEditor = async (item?: Artifact) => {
    setError('')
    if (!item) {
      setEditingArtifact(null)
      setEditorOpen(true)
      return
    }
    try {
      setEditingArtifact(await api.artifact(item.id))
      setEditorOpen(true)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not open this artifact.')
    }
  }

  const handleSaved = useCallback((saved: ArtifactDetails) => {
    setArtifacts(current => {
      const next = {
        id: saved.id,
        title: saved.title,
        contentPreview: preview(saved.content),
        contentType: saved.contentType,
        category: saved.category,
        language: saved.language,
        projectId: saved.projectId,
        projectName: saved.projectName,
        conversationId: saved.conversationId,
        conversationTitle: saved.conversationTitle,
        isPinned: saved.isPinned,
        isFavourite: saved.isFavourite,
        createdAt: saved.createdAt,
        updatedAt: saved.updatedAt,
      } satisfies Artifact
      return [next, ...current.filter(item => item.id !== saved.id)]
    })
    setNotice('Artifact saved.')
  }, [])

  const saveResponse = async (messageId: string) => {
    try {
      await api.createArtifactFromMessage(messageId)
      setNotice('Assistant response saved as an artifact.')
      await refresh()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not save this response.')
    }
  }

  const toggleFlag = async (item: Artifact, flag: 'pin' | 'favourite') => {
    try {
      const saved = await api.setArtifactFlags(
        item.id,
        flag === 'pin' ? !item.isPinned : item.isPinned,
        flag === 'favourite' ? !item.isFavourite : item.isFavourite,
      )
      handleSaved(saved)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not update this artifact.')
    }
  }

  const duplicate = async (item: Artifact) => {
    try {
      await api.duplicateArtifact(item.id)
      setNotice(`Duplicated “${item.title}”.`)
      await refresh()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not duplicate this artifact.')
    }
  }

  const remove = async (item: Artifact) => {
    if (!window.confirm(`Delete “${item.title}”? This also deletes its version history.`)) return
    try {
      await api.removeArtifact(item.id)
      setNotice('Artifact deleted.')
      await refresh()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not delete this artifact.')
    }
  }

  const copy = async (item: Artifact) => {
    try {
      const full = await api.artifact(item.id)
      await navigator.clipboard.writeText(full.content)
      setNotice('Artifact copied to clipboard.')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not copy this artifact.')
    }
  }

  const exportPdf = async (item: Artifact) => {
    try {
      const full = await api.artifact(item.id)
      await downloadArtifactPdf(full.title, full.content)
      setNotice('PDF export created.')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not export a PDF.')
    }
  }

  const artifactCard = (item: Artifact) => (
    <article key={item.id} className="flex min-w-0 flex-col rounded-xl border border-rule bg-white p-4 shadow-sm">
      <div className="flex items-start justify-between gap-3">
        <button type="button" onClick={() => void openEditor(item)} className="min-w-0 text-left">
          <h3 className="truncate font-display font-semibold text-ink hover:text-patina-dark">{item.title}</h3>
          <div className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-ink-soft">
            <span>{item.category}</span>
            {item.projectName && <span>· {item.projectName}</span>}
            <span>· {item.contentType === 'code' ? `Code${item.language ? ` · ${item.language}` : ''}` : item.contentType}</span>
          </div>
        </button>
        <div className="flex shrink-0 gap-1">
          <button type="button" aria-label={item.isPinned ? 'Unpin artifact' : 'Pin artifact'}
            aria-pressed={item.isPinned} onClick={() => void toggleFlag(item, 'pin')}
            className={`rounded-md px-2 py-1 text-sm ${item.isPinned ? 'bg-patina/10 text-patina-dark' : 'text-ink-soft hover:bg-mist'}`}>⌖</button>
          <button type="button" aria-label={item.isFavourite ? 'Remove favourite' : 'Favourite artifact'}
            aria-pressed={item.isFavourite} onClick={() => void toggleFlag(item, 'favourite')}
            className={`rounded-md px-2 py-1 text-sm ${item.isFavourite ? 'bg-bronze/10 text-bronze' : 'text-ink-soft hover:bg-mist'}`}>★</button>
        </div>
      </div>
      <button type="button" onClick={() => void openEditor(item)} className="mt-3 min-h-14 flex-1 text-left">
        <p className="whitespace-pre-wrap break-words text-sm leading-relaxed text-ink-soft">{preview(item.contentPreview)}</p>
      </button>
      <div className="mt-3 flex flex-wrap items-center justify-between gap-2 border-t border-rule pt-3">
        <div className="text-xs text-ink-soft">
          <span>Created {new Date(item.createdAt).toLocaleDateString()}</span>
          <span className="mx-1">·</span>
          <span>Modified {new Date(item.updatedAt).toLocaleDateString()}</span>
          {item.conversationId && item.conversationTitle && (
            <button type="button" onClick={() => onOpenConversation(item.conversationId!)}
              className="ml-2 text-patina-dark underline">Open conversation</button>
          )}
        </div>
        <div className="flex flex-wrap gap-1.5">
          <button type="button" onClick={() => void copy(item)} className="rounded-md border border-rule px-2 py-1 text-xs hover:bg-mist">Copy</button>
          {item.contentType === 'code'
            ? <a href={`/api/artifacts/${item.id}/export?format=code`} download
                className="rounded-md border border-rule px-2 py-1 text-xs hover:bg-mist">Download code</a>
            : <>
              <a href={`/api/artifacts/${item.id}/export?format=md`} download
                className="rounded-md border border-rule px-2 py-1 text-xs hover:bg-mist">Markdown</a>
              <a href={`/api/artifacts/${item.id}/export?format=txt`} download
                className="rounded-md border border-rule px-2 py-1 text-xs hover:bg-mist">TXT</a>
              <button type="button" onClick={() => void exportPdf(item)}
                className="rounded-md border border-rule px-2 py-1 text-xs hover:bg-mist">PDF</button>
            </>}
          <button type="button" onClick={() => void duplicate(item)} className="rounded-md border border-rule px-2 py-1 text-xs hover:bg-mist">Duplicate</button>
          <button type="button" onClick={() => void remove(item)} className="rounded-md border border-rule px-2 py-1 text-xs text-bronze hover:bg-bronze/5">Delete</button>
        </div>
      </div>
    </article>
  )

  if (editorOpen) return (
    <div className="mx-auto max-w-6xl px-4 py-6 md:px-8">
      <ArtifactEditor
        key={editingArtifact?.id ?? 'new'}
        artifact={editingArtifact}
        projects={projects}
        onClose={() => { setEditorOpen(false); setEditingArtifact(null); void refresh() }}
        onOpenConversation={onOpenConversation}
        onSaved={handleSaved}
      />
    </div>
  )

  return (
    <div className="mx-auto max-w-7xl px-4 py-8 md:px-8">
      <header className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <p className="text-sm font-semibold uppercase tracking-wide text-patina-dark">Your workspace</p>
          <h1 className="mt-1 font-display text-3xl font-semibold">Artifacts</h1>
          <p className="mt-2 text-ink-soft">Create, edit, organize and reuse your AI-generated work.</p>
        </div>
        <button type="button" onClick={() => void openEditor()}
          className="rounded-xl bg-patina px-4 py-2.5 font-medium text-white shadow-sm hover:bg-patina-dark">
          + Create artifact
        </button>
      </header>

      {notice && <p className="mt-4 text-sm text-patina-dark" role="status">{notice}</p>}
      {error && <p className="mt-4 rounded-lg border border-bronze/30 bg-white px-3 py-2 text-sm text-bronze" role="alert">{error}</p>}

      <div className="mt-6 grid gap-3 rounded-xl border border-rule bg-white p-3 md:grid-cols-[minmax(12rem,1fr)_auto_auto_auto]">
        <label className="relative">
          <span className="sr-only">Search artifacts</span>
          <input value={search} onChange={event => setSearch(event.target.value)} placeholder="Search title and content…"
            className="w-full rounded-lg border border-rule px-3 py-2 pl-9 outline-none focus:border-patina" />
          <span aria-hidden="true" className="absolute left-3 top-2.5 text-ink-soft">⌕</span>
        </label>
        <label className="text-sm">
          <span className="sr-only">Filter by category</span>
          <select value={category} onChange={event => setCategory(event.target.value)}
            className="h-full w-full rounded-lg border border-rule bg-white px-3 py-2">
            <option value="">All categories</option>
            {CATEGORIES.map(value => <option key={value}>{value}</option>)}
          </select>
        </label>
        <label className="text-sm">
          <span className="sr-only">Filter by project</span>
          <select value={projectId} onChange={event => setProjectId(event.target.value)}
            className="h-full w-full rounded-lg border border-rule bg-white px-3 py-2">
            <option value="">All projects</option>
            {projects.map(project => <option key={project.id} value={project.id}>{project.name}</option>)}
          </select>
        </label>
        <label className="text-sm">
          <span className="sr-only">Sort artifacts</span>
          <select value={sortBy} onChange={event => setSortBy(event.target.value)}
            className="h-full w-full rounded-lg border border-rule bg-white px-3 py-2">
            <option value="updatedAt">Recently modified</option>
            <option value="createdAt">Recently created</option>
          </select>
        </label>
      </div>

      <nav className="mt-4 flex gap-2" aria-label="Artifact filters">
        {([
          ['all', 'All artifacts'],
          ['pinned', 'Pinned'],
          ['favourites', 'Favourites'],
        ] as const).map(([id, label]) => (
          <button key={id} type="button" aria-pressed={tab === id} onClick={() => setTab(id)}
            className={`rounded-full px-4 py-2 text-sm ${tab === id ? 'bg-ink text-white' : 'border border-rule bg-white hover:bg-mist'}`}>
            {label}
          </button>
        ))}
      </nav>

      {loading && <p className="mt-6 text-sm text-ink-soft" role="status">Loading artifacts…</p>}
      {!loading && tab === 'all' && pinned.length > 0 && (
        <section className="mt-7">
          <h2 className="mb-3 font-display text-lg font-semibold">Pinned artifacts</h2>
          <div className="grid gap-3 lg:grid-cols-2">{pinned.map(artifactCard)}</div>
        </section>
      )}
      {!loading && tab === 'all' && recent.length > 0 && (
        <section className="mt-7">
          <h2 className="mb-3 font-display text-lg font-semibold">Recently modified</h2>
          <div className="grid gap-3 lg:grid-cols-2">{recent.map(artifactCard)}</div>
        </section>
      )}
      {!loading && (
        <section className="mt-7">
          <h2 className="mb-3 font-display text-lg font-semibold">
            {tab === 'pinned' ? 'Pinned' : tab === 'favourites' ? 'Favourites' : 'All artifacts'}
            <span className="ml-2 text-sm font-normal text-ink-soft">{artifacts.length}</span>
          </h2>
          {artifacts.length
            ? <div className="grid gap-3 lg:grid-cols-2">{artifacts.map(artifactCard)}</div>
            : <div className="rounded-xl border border-dashed border-rule bg-white p-8 text-center">
              <p className="font-medium">No artifacts found</p>
              <p className="mt-1 text-sm text-ink-soft">Create an artifact or adjust your search and filters.</p>
              <button type="button" onClick={() => void openEditor()}
                className="mt-4 rounded-lg border border-rule px-3 py-2 text-sm hover:bg-mist">Create artifact</button>
            </div>}
        </section>
      )}

      {!loading && tab === 'all' && responses.length > 0 && (
        <details className="mt-8 rounded-xl border border-rule bg-white p-4">
          <summary className="cursor-pointer font-display font-semibold">Save an assistant response as an artifact</summary>
          <p className="mb-3 mt-2 text-sm text-ink-soft">Recent conversation replies remain available here for saving into your workspace.</p>
          <div className="space-y-3">
            {responses.map(response => (
              <article key={response.messageId} className="rounded-lg border border-rule p-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div>
                    <p className="text-sm font-medium">{response.conversationTitle}</p>
                    <time dateTime={response.createdAt} className="text-xs text-ink-soft">{new Date(response.createdAt).toLocaleString()}</time>
                  </div>
                  <div className="flex items-center gap-2">
                    {response.hasSavedArtifact && <span className="text-xs text-patina-dark">Already saved</span>}
                    <button type="button" onClick={() => void saveResponse(response.messageId)}
                      className="rounded-lg border border-rule px-3 py-1.5 text-xs hover:bg-mist">
                      {response.hasSavedArtifact ? 'Save another copy' : 'Save as artifact'}
                    </button>
                  </div>
                </div>
                <p className="mt-2 whitespace-pre-wrap break-words text-sm text-ink-soft">{preview(response.contentPreview)}</p>
                <button type="button" onClick={() => onOpenConversation(response.conversationId)}
                  className="mt-2 text-xs text-patina-dark underline">Open conversation</button>
              </article>
            ))}
          </div>
        </details>
      )}
    </div>
  )
}
