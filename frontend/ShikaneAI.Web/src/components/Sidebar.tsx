import { useState, type FormEvent } from 'react'
import type { AuthenticatedUser, Conv, Project } from '../api'
import { LogoMark, Wordmark } from './Logo'

interface Props {
  user: AuthenticatedUser
  onSignOut: () => void
  conversations: Conv[]
  projects: Project[]
  activeId: string | null
  selectedProjectId: string | null
  view: 'chat' | 'settings' | 'video'
  search: string
  error: string
  onNew: () => void
  onOpen: (id: string) => void
  onDelete: (id: string) => void
  onSearch: (query: string) => void
  onCreateProject: (name: string) => Promise<void>
  onPinConversation: (conversation: Conv) => void
  onPinProject: (project: Project) => void
  onMoveConversation: (conversationId: string, projectId: string | null) => void
  onSelectProject: (id: string | null) => void
  onVideo: () => void
  onSettings: () => void
}

export default function Sidebar({
  user, onSignOut, conversations, projects, activeId, selectedProjectId, view, search, error,
  onNew, onOpen, onDelete, onSearch, onCreateProject, onPinConversation,
  onPinProject, onMoveConversation, onSelectProject, onSettings,
  onVideo,
}: Props) {
  const [creatingProject, setCreatingProject] = useState(false)
  const [projectName, setProjectName] = useState('')
  const [createError, setCreateError] = useState('')
  const pinnedConversations = conversations.filter(c => c.isPinned)
  const visibleConversations = conversations.filter(c => !selectedProjectId || c.projectId === selectedProjectId)
  const pinnedProjects = projects.filter(p => p.isPinned)

  const createProject = async (event: FormEvent) => {
    event.preventDefault()
    const name = projectName.trim()
    if (!name) return
    try {
      await onCreateProject(name)
      setProjectName('')
      setCreatingProject(false)
      setCreateError('')
    } catch (e) {
      setCreateError(e instanceof Error ? e.message : 'Could not create project.')
    }
  }

  const conversationList = (items: Conv[]) => items.map(c => (
    <div key={c.id}
      className={`group flex items-center rounded-lg ${c.id === activeId && view === 'chat' ? 'bg-ink-soft' : 'hover:bg-ink-soft/60'}`}>
      <button onClick={() => onOpen(c.id)} className="min-w-0 flex-1 truncate px-3 py-2 text-left text-sm">
        {c.title}
      </button>
      <select value={c.projectId ?? ''} aria-label={`Move ${c.title} to a project`}
        onChange={event => onMoveConversation(c.id, event.target.value || null)}
        className="max-w-20 bg-transparent px-1 py-2 text-xs text-mist/50 opacity-0 focus:opacity-100 group-hover:opacity-100">
        <option value="" className="bg-ink">No project</option>
        {projects.map(project => <option key={project.id} value={project.id} className="bg-ink">{project.name}</option>)}
      </select>
      <button onClick={() => onPinConversation(c)} aria-label={`${c.isPinned ? 'Unpin' : 'Pin'} ${c.title}`}
        title={c.isPinned ? 'Unpin conversation' : 'Pin conversation'}
        className="px-2 py-2 text-xs text-mist/50 hover:text-bronze focus:opacity-100 group-hover:opacity-100">
        {c.isPinned ? '★' : '☆'}
      </button>
      <button onClick={() => onDelete(c.id)} aria-label={`Delete ${c.title}`}
        className="px-2 py-2 text-xs text-mist/50 hover:text-bronze focus:opacity-100 group-hover:opacity-100">
        Delete
      </button>
    </div>
  ))

  return (
    <aside className="flex h-full w-72 flex-col bg-ink text-mist">
      <div className="flex items-center gap-3 px-5 py-5">
        <LogoMark size={30} />
        <Wordmark light />
      </div>

      <div className="space-y-2 px-4">
        <button onClick={onNew}
          className="w-full rounded-lg bg-patina px-4 py-2.5 text-left text-sm font-medium text-white hover:bg-patina-dark">
          + New conversation
        </button>
        <button onClick={() => { setCreatingProject(value => !value); setCreateError('') }}
          className="w-full rounded-lg border border-ink-line px-4 py-2 text-left text-sm hover:bg-ink-soft">
          + Create project
        </button>
        {creatingProject && (
          <form onSubmit={createProject} className="space-y-2 rounded-lg bg-ink-soft p-3">
            <label htmlFor="project-name" className="block text-xs text-mist/70">Project name</label>
            <input id="project-name" autoFocus maxLength={100} value={projectName}
              onChange={event => setProjectName(event.target.value)} placeholder="e.g. Website redesign"
              className="w-full rounded-md border border-ink-line bg-ink px-3 py-2 text-sm text-mist placeholder:text-mist/40" />
            {createError && <p className="text-xs text-bronze" role="alert">{createError}</p>}
            <div className="flex justify-end gap-2">
              <button type="button" onClick={() => setCreatingProject(false)} className="px-2 py-1 text-xs text-mist/70">Cancel</button>
              <button type="submit" disabled={!projectName.trim()}
                className="rounded-md bg-patina px-3 py-1 text-xs text-white disabled:opacity-40">Create</button>
            </div>
          </form>
        )}
      </div>

      <nav className="mt-4 flex-1 overflow-y-auto px-2 pb-3" aria-label="Conversation navigation">
        <button onClick={onVideo}
          className={`mt-1 w-full rounded-lg px-3 py-2 text-left text-sm hover:bg-ink-soft ${view === 'video' ? 'bg-ink-soft' : ''}`}>
          AI Video Studio
        </button>

        <section className="mt-5" aria-label="Projects">
          <h2 className="px-3 pb-1 text-xs font-semibold uppercase tracking-wide text-mist/50">Projects</h2>
          {selectedProjectId && <p className="px-3 pb-1 text-xs text-mist/40">New conversations will be added to this project.</p>}
          {pinnedProjects.length === 0 && <p className="px-3 py-1 text-xs text-mist/40">No pinned projects</p>}
          {pinnedProjects.map(project => (
            <div key={project.id} className={`group flex items-center rounded-lg ${selectedProjectId === project.id ? 'bg-ink-soft' : 'hover:bg-ink-soft/60'}`}>
              <button onClick={() => onSelectProject(project.id)} className="min-w-0 flex-1 truncate px-3 py-2 text-left text-sm">
                {project.name}
              </button>
              <button onClick={() => onPinProject(project)} aria-label={`Unpin ${project.name}`} title="Unpin project"
                className="px-3 py-2 text-xs text-mist/50 hover:text-bronze">★</button>
            </div>
          ))}
          {projects.filter(p => !p.isPinned).map(project => (
            <div key={project.id} className={`group flex items-center rounded-lg ${selectedProjectId === project.id ? 'bg-ink-soft' : 'hover:bg-ink-soft/60'}`}>
              <button onClick={() => onSelectProject(project.id)} className="min-w-0 flex-1 truncate px-3 py-2 text-left text-sm">
                {project.name}
              </button>
              <button onClick={() => onPinProject(project)} aria-label={`Pin ${project.name}`} title="Pin project"
                className="px-3 py-2 text-xs text-mist/50 hover:text-bronze">☆</button>
            </div>
          ))}
        </section>

        <section className="mt-5" aria-label="Pinned conversations">
          <h2 className="px-3 pb-1 text-xs font-semibold uppercase tracking-wide text-mist/50">Pinned conversations</h2>
          {pinnedConversations.length === 0 && <p className="px-3 py-1 text-xs text-mist/40">No pinned conversations</p>}
          {conversationList(pinnedConversations)}
        </section>

        <section className="mt-5" aria-label="Conversation history">
          <div className="flex items-center justify-between px-3 pb-2">
            <h2 className="text-xs font-semibold uppercase tracking-wide text-mist/50">
              {selectedProjectId ? projects.find(p => p.id === selectedProjectId)?.name ?? 'Project' : 'History'}
            </h2>
            {selectedProjectId && <button onClick={() => onSelectProject(null)} className="text-xs text-mist/60 hover:text-white">All</button>}
          </div>
          <label className="sr-only" htmlFor="conversation-search">Search conversation history</label>
          <input id="conversation-search" type="search" value={search} onChange={event => onSearch(event.target.value)}
            placeholder="Search history"
            className="mb-2 w-full rounded-lg border border-ink-line bg-ink-soft px-3 py-2 text-sm text-mist placeholder:text-mist/45" />
          {error && <p className="px-3 py-2 text-xs text-bronze" role="alert">{error}</p>}
          {visibleConversations.length === 0 && (
            <p className="px-3 py-2 text-xs text-mist/50">{search ? 'No matching conversations.' : 'Your conversations will appear here.'}</p>
          )}
          {conversationList(visibleConversations)}
        </section>
      </nav>

      <div className="border-t border-ink-line p-4">
        <p className="truncate px-3 text-xs text-mist/60">{user.email}</p>
        <button onClick={onSignOut}
          className="mt-1 w-full rounded-lg px-3 py-2 text-left text-sm text-mist/80 hover:bg-ink-soft hover:text-white">
          Sign out
        </button>
        <button onClick={onSettings}
          className={`w-full rounded-lg px-3 py-2 text-left text-sm hover:bg-ink-soft ${view === 'settings' ? 'bg-ink-soft' : ''}`}>
          Settings
        </button>
      </div>
    </aside>
  )
}
