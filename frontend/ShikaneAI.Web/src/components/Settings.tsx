import { useEffect, useState } from 'react'
import { api, type Settings as S } from '../api'

export default function Settings() {
  const [s, setS] = useState<S | null>(null)
  const [err, setErr] = useState(false)
  useEffect(() => { api.settings().then(setS).catch(() => setErr(true)) }, [])

  const rows: [string, string][] = s ? [
    ['Assistant', s.assistant],
    ['Tagline', s.tagline],
    ['Language model provider', s.provider],
    ['Model', s.model],
    ['Image analysis model', s.visionModel || 'Unavailable. Update and restart the API server.'],
    ['Temperature', String(s.temperature)],
    ['Messages sent as context', String(s.historyMessages)],
    ['API key', s.configured ? 'Configured' : 'Missing. Set Llm__ApiKey on the API.'],
    ['Web search', s.webSearchConfigured ? 'Tavily configured' : 'Not configured. Set Tavily__ApiKey on the API.'],
  ] : []

  return (
    <div className="mx-auto w-full max-w-2xl px-6 py-10">
      <h1 className="font-display text-2xl font-semibold">Settings</h1>
      <p className="mt-2 text-ink-soft">
        SHIKANE AI is configured on the server. Change these values in appsettings.json or with environment variables.
      </p>
      {err && <p className="mt-6 text-bronze">Could not load settings. Check that the API is running.</p>}
      <dl className="mt-8 divide-y divide-rule border-y border-rule">
        {rows.map(([k, v]) => (
          <div key={k} className="grid grid-cols-3 gap-4 py-3 text-sm">
            <dt className="text-ink-soft">{k}</dt>
            <dd className="col-span-2 font-medium">{v}</dd>
          </div>
        ))}
      </dl>
    </div>
  )
}
