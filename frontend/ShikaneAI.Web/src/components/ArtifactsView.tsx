import ReactMarkdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import type { Artifact } from '../api'

interface Props {
  artifacts: Artifact[]
  error: string
  onOpenConversation: (id: string) => void
}

export default function ArtifactsView({ artifacts, error, onOpenConversation }: Props) {
  return (
    <div className="mx-auto max-w-4xl px-6 py-10">
      <h1 className="font-display text-3xl font-semibold">Artifacts</h1>
      <p className="mt-2 text-ink-soft">Generated answers and outputs from your conversations.</p>
      {error && <p className="mt-6 text-sm text-bronze" role="alert">{error}</p>}
      {!error && artifacts.length === 0 && (
        <p className="mt-8 rounded-xl border border-rule bg-white p-6 text-ink-soft">Generated outputs will appear here as you chat.</p>
      )}
      <div className="mt-6 space-y-4">
        {artifacts.map(artifact => (
          <article key={artifact.id} className="rounded-xl border border-rule bg-white p-5">
            <div className="flex flex-wrap items-start justify-between gap-3 border-b border-rule pb-3">
              <div>
                <h2 className="font-display font-semibold">{artifact.conversationTitle}</h2>
                <time dateTime={artifact.createdAt} className="mt-1 block text-xs text-ink-soft">
                  {new Date(artifact.createdAt).toLocaleString()}
                </time>
              </div>
              <button onClick={() => onOpenConversation(artifact.conversationId)}
                className="rounded-lg border border-rule px-3 py-1.5 text-sm hover:bg-mist">
                Open conversation
              </button>
            </div>
            <div className="md mt-4 max-h-96 overflow-y-auto break-words">
              <ReactMarkdown remarkPlugins={[remarkGfm]}>{artifact.content}</ReactMarkdown>
            </div>
          </article>
        ))}
      </div>
    </div>
  )
}
