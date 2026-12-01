import type { Conv } from '../api'
import { LogoMark, Wordmark } from './Logo'

interface Props {
  conversations: Conv[]
  activeId: string | null
  view: 'chat' | 'settings'
  onNew: () => void
  onOpen: (id: string) => void
  onDelete: (id: string) => void
  onSettings: () => void
}

export default function Sidebar({ conversations, activeId, view, onNew, onOpen, onDelete, onSettings }: Props) {
  return (
    <aside className="flex h-full w-72 flex-col bg-ink text-mist">
      <div className="flex items-center gap-3 px-5 py-5">
        <LogoMark size={30} />
        <Wordmark light />
      </div>

      <div className="px-4">
        <button onClick={onNew}
          className="w-full rounded-lg bg-patina px-4 py-2.5 text-left text-sm font-medium text-white hover:bg-patina-dark">
          New conversation
        </button>
      </div>

      <nav className="mt-5 flex-1 overflow-y-auto px-2" aria-label="Conversation history">
        {conversations.length === 0 && (
          <p className="px-3 text-sm text-mist/60">Your conversations will appear here.</p>
        )}
        {conversations.map(c => (
          <div key={c.id}
            className={`group flex items-center rounded-lg ${c.id === activeId && view === 'chat' ? 'bg-ink-soft' : 'hover:bg-ink-soft/60'}`}>
            <button onClick={() => onOpen(c.id)} className="min-w-0 flex-1 truncate px-3 py-2 text-left text-sm">
              {c.title}
            </button>
            <button onClick={() => onDelete(c.id)} aria-label={`Delete ${c.title}`}
              className="px-3 py-2 text-sm text-mist/50 opacity-0 hover:text-bronze focus:opacity-100 group-hover:opacity-100">
              Delete
            </button>
          </div>
        ))}
      </nav>

      <div className="border-t border-ink-line p-4">
        <button onClick={onSettings}
          className={`w-full rounded-lg px-3 py-2 text-left text-sm hover:bg-ink-soft ${view === 'settings' ? 'bg-ink-soft' : ''}`}>
          Settings
        </button>
      </div>
    </aside>
  )
}
