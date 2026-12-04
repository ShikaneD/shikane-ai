import { useState, type FormEvent } from 'react'
import { api, type AuthenticatedUser } from '../api'
import { LogoMark, Wordmark } from './Logo'

interface Props {
  initialError?: string
  onAuthenticated: (user: AuthenticatedUser) => void
}

export default function AuthPage({ initialError = '', onAuthenticated }: Props) {
  const [registering, setRegistering] = useState(false)
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState(initialError)
  const [busy, setBusy] = useState(false)

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError('')
    try {
      if (registering) await api.register(email.trim(), password)
      await api.signIn(email.trim(), password)
      onAuthenticated(await api.currentUser())
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not authenticate.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <main className="flex min-h-full items-center justify-center bg-mist px-5 py-10">
      <div className="w-full max-w-md">
        <div className="mb-8 flex items-center justify-center gap-3">
          <LogoMark size={36} />
          <Wordmark />
        </div>
        <form onSubmit={submit} className="space-y-5 rounded-2xl border border-rule bg-white p-6 shadow-sm md:p-8">
          <div>
            <h1 className="font-display text-2xl font-semibold">
              {registering ? 'Create your account' : 'Sign in to SHIKANE AI'}
            </h1>
            <p className="mt-2 text-sm text-ink-soft">
              One secure account opens your private SHIKANE AI workspace.
            </p>
          </div>
          <label className="block text-sm">
            <span className="mb-2 block font-medium">Email</span>
            <input required type="email" autoComplete="email" value={email}
              onChange={event => setEmail(event.target.value)}
              className="w-full rounded-lg border border-rule px-3 py-2.5" />
          </label>
          <label className="block text-sm">
            <span className="mb-2 block font-medium">Password</span>
            <input required type="password" autoComplete={registering ? 'new-password' : 'current-password'}
              value={password} onChange={event => setPassword(event.target.value)}
              className="w-full rounded-lg border border-rule px-3 py-2.5" />
            {registering && (
              <span className="mt-1 block text-xs text-ink-soft">
                Use at least 12 characters with uppercase, lowercase, a number, and a symbol.
              </span>
            )}
          </label>
          {error && <p className="text-sm text-bronze" role="alert">{error}</p>}
          <div className="flex flex-wrap items-center gap-4">
            <button type="submit" disabled={busy}
              className="rounded-xl bg-patina px-6 py-3 text-sm font-semibold text-white hover:bg-patina-dark disabled:opacity-40">
              {busy ? 'Please wait…' : registering ? 'Create account' : 'Sign in'}
            </button>
            <button type="button" onClick={() => { setRegistering(value => !value); setError('') }}
              className="text-sm text-patina-dark hover:underline">
              {registering ? 'Already have an account? Sign in' : 'Create an account'}
            </button>
          </div>
        </form>
      </div>
    </main>
  )
}
