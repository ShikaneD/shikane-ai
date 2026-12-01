export function LogoMark({ size = 28, pulse = false }: { size?: number; pulse?: boolean }) {
  return (
    <svg width={size} height={size} viewBox="0 0 64 64" aria-hidden className={pulse ? 'motion-safe:animate-pulse' : ''}>
      <rect width="64" height="64" rx="14" fill="#16242D" />
      <circle cx="32" cy="30" r="15" fill="none" stroke="#2F8F7B" strokeWidth="5" />
      <circle cx="32" cy="30" r="5" fill="#B8864B" />
      <rect x="26" y="49" width="12" height="4" rx="2" fill="#EEF1F0" />
    </svg>
  )
}

export function Wordmark({ light = false }: { light?: boolean }) {
  return (
    <span className={`font-display text-lg font-semibold tracking-wide ${light ? 'text-mist' : 'text-ink'}`}>
      SHIKANE AI
    </span>
  )
}
