import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { api, type VideoCapabilities, type VideoJob, type VideoQuota } from '../api'
import { readImageFile } from '../imageUtils'

const STYLES = ['2D', '3D', 'Cartoon', 'Anime', 'Cinematic', 'Realistic']
const ACTIVE_STATUSES = new Set(['Queued', 'Processing', 'Cancelling'])
const DURATIONS = [15, 30, 60, 90, 120, 180, 240, 290]
const formatDuration = (seconds: number) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`

export default function VideoStudio() {
  const [jobs, setJobs] = useState<VideoJob[]>([])
  const [quota, setQuota] = useState<VideoQuota | null>(null)
  const [capabilities, setCapabilities] = useState<VideoCapabilities | null>(null)
  const [capabilitiesError, setCapabilitiesError] = useState('')
  const [generationMode, setGenerationMode] = useState<'programmatic' | 'ai-video'>('programmatic')
  const [prompt, setPrompt] = useState('')
  const [style, setStyle] = useState('Cinematic')
  const [aspectRatio, setAspectRatio] = useState('16:9')
  const [resolution, setResolution] = useState('480p')
  const [durationSeconds, setDurationSeconds] = useState(30)
  const [seed, setSeed] = useState(-1)
  const [narrationEnabled, setNarrationEnabled] = useState(true)
  const [subtitlesEnabled, setSubtitlesEnabled] = useState(true)
  const [imageDataUrl, setImageDataUrl] = useState<string | null>(null)
  const [imageError, setImageError] = useState('')
  const [loading, setLoading] = useState(true)
  const [creating, setCreating] = useState(false)
  const [deletingId, setDeletingId] = useState<string | null>(null)
  const [error, setError] = useState('')
  const [libraryError, setLibraryError] = useState('')
  const fileRef = useRef<HTMLInputElement>(null)

  const refreshJobs = useCallback(async () => {
    try {
      const history = await api.videoHistory()
      setJobs(history.jobs)
      setQuota(history.quota)
      setLibraryError('')
    } catch (reason) {
      setLibraryError(reason instanceof Error ? reason.message : 'Could not load the video library.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => { void refreshJobs() }, [refreshJobs])

  useEffect(() => {
    void api.videoCapabilities()
      .then(setCapabilities)
      .catch(reason => setCapabilitiesError(
        reason instanceof Error ? reason.message : 'Could not load video-generation capabilities.',
      ))
  }, [])

  useEffect(() => {
    if (!jobs.some(job => ACTIVE_STATUSES.has(job.status))) return
    const timer = window.setInterval(() => { void refreshJobs() }, 2000)
    return () => window.clearInterval(timer)
  }, [jobs, refreshJobs])

  const attachImage = (file: File) => {
    setImageError('')
    setImageDataUrl(null)
    void readImageFile(file)
      .then(setImageDataUrl)
      .catch(reason => setImageError(reason instanceof Error ? reason.message : 'Could not read the selected image.'))
  }

  const generate = async (event: FormEvent) => {
    event.preventDefault()
    if (!prompt.trim() || creating) return
    setCreating(true)
    setError('')
    try {
      const job = await api.createVideo({
        prompt: prompt.trim(),
        generationMode,
        style,
        aspectRatio,
        resolution,
        durationSeconds,
        seed,
        imageDataUrl,
        narrationEnabled,
        subtitlesEnabled,
      })
      setQuota(job.quota)
      setJobs(current => [job, ...current.filter(existing => existing.jobId !== job.jobId)])
      setImageDataUrl(null)
      setPrompt('')
      await refreshJobs()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not queue the video.')
      await refreshJobs()
    } finally {
      setCreating(false)
    }
  }

  const deleteJob = async (job: VideoJob) => {
    setDeletingId(job.jobId)
    setError('')
    try {
      if (ACTIVE_STATUSES.has(job.status)) {
        await api.removeVideoJob(job.jobId)
        setJobs(current => current.map(item => item.jobId === job.jobId
          ? { ...item, status: 'Cancelling', currentStage: 'Cancelling' }
          : item))
      } else if (job.videoId) {
        await api.removeVideo(job.videoId)
        setJobs(current => current.filter(item => item.jobId !== job.jobId))
      } else {
        await api.removeVideoJob(job.jobId)
        setJobs(current => current.filter(item => item.jobId !== job.jobId))
      }
      await refreshJobs()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not remove the video.')
    } finally {
      setDeletingId(null)
    }
  }

  const reuseJob = (job: VideoJob) => {
    setPrompt(job.prompt)
    setStyle(job.style)
    setAspectRatio(job.aspectRatio)
    setResolution(job.resolution)
    setDurationSeconds(job.durationSeconds)
    setSeed(job.seed)
    setNarrationEnabled(job.narrationEnabled)
    setSubtitlesEnabled(job.subtitlesEnabled)
    setImageDataUrl(null)
    setImageError('')
    window.scrollTo({ top: 0, behavior: 'smooth' })
  }

  return (
    <div className="mx-auto w-full max-w-6xl px-5 py-8 md:px-8">
      <header className="mb-8 flex flex-wrap items-end justify-between gap-4">
        <div>
          <p className="text-sm font-semibold uppercase tracking-[0.18em] text-patina-dark">Creative studio</p>
          <h1 className="mt-2 font-display text-3xl font-semibold">Video Studio</h1>
          <p className="mt-2 max-w-3xl text-ink-soft">
            Create private, prompt-based video projects on your SHIKANE AI server.
          </p>
        </div>
      </header>

      <div className="mb-8 rounded-xl border border-patina/30 bg-white p-4 text-sm text-ink-soft">
        <strong className="text-ink">Generation modes</strong>
        <p className="mt-1">
          Programmatic animation is available and creates vector-style scenes with FFmpeg. It is not AI-generated footage.
        </p>
        <p className="mt-1">
          Genuine AI video generation is {capabilities?.genuineAiVideoAvailable ? 'available' : 'not configured'}.
          {' '}{capabilitiesError || capabilities?.genuineAiVideoUnavailableReason || 'Checking provider availability…'}
        </p>
        {capabilitiesError && <p className="mt-1 text-bronze" role="alert">{capabilitiesError}</p>}
      </div>

      <>
            <fieldset className="mb-5 rounded-xl border border-rule bg-white p-4">
              <legend className="px-1 text-sm font-semibold">Generation mode</legend>
              <label className="flex items-start gap-3 py-2 text-sm">
                <input type="radio" name="generation-mode" value="programmatic" checked={generationMode === 'programmatic'}
                  onChange={() => setGenerationMode('programmatic')} className="mt-1 accent-patina" />
                <span><strong>Programmatic animation</strong><span className="block text-xs text-ink-soft">Procedural visuals rendered locally; not AI-generated footage.</span></span>
              </label>
              <label className="flex items-start gap-3 py-2 text-sm text-ink-soft">
                <input type="radio" name="generation-mode" value="ai-video" checked={generationMode === 'ai-video'}
                  disabled={!capabilities?.genuineAiVideoAvailable}
                  onChange={() => setGenerationMode('ai-video')} className="mt-1" />
                <span><strong>Genuine AI-generated video</strong><span className="block text-xs">{capabilities?.genuineAiVideoUnavailableReason || 'No genuine video provider is currently configured.'}</span></span>
              </label>
            </fieldset>
            <div className="mb-5 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-rule bg-white px-4 py-3">
              <div>
                <p className="text-sm font-semibold">Daily allowance</p>
                <p className="text-xs text-ink-soft">Resets at {quota ? new Date(quota.resetAt).toLocaleString() : 'UTC midnight'}</p>
              </div>
              <p className="text-lg font-semibold text-patina-dark">
                {quota ? `${quota.videosGenerated}/${quota.dailyLimit}` : '—/10'}
                <span className="ml-2 text-sm font-normal text-ink-soft">({quota?.remainingVideos ?? 0} remaining)</span>
              </p>
            </div>

            <form onSubmit={generate} className="space-y-5 rounded-2xl border border-rule bg-white p-5 shadow-sm md:p-7">
              <div>
                <label htmlFor="video-prompt" className="mb-2 block text-sm font-semibold">Describe your video</label>
                <textarea
                  id="video-prompt"
                  value={prompt}
                  maxLength={2000}
                  rows={4}
                  onChange={event => setPrompt(event.target.value)}
                  onPaste={event => {
                    const imageItem = Array.from(event.clipboardData.items)
                      .find(item => item.kind === 'file' && item.type.startsWith('image/'))
                    const file = imageItem?.getAsFile()
                    if (!file) return
                    event.preventDefault()
                    attachImage(file)
                  }}
                  placeholder="A tiny paper boat sailing through a moonlit city canal, gentle camera movement..."
                  className="w-full resize-y rounded-xl border border-rule px-4 py-3 outline-none focus:border-patina"
                />
                <p className="mt-1 text-right text-xs text-ink-soft">{prompt.length}/2,000</p>
              </div>

              <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
                <label className="text-sm">
                  <span className="mb-2 block font-medium">Animation style</span>
                  <select value={style} onChange={event => setStyle(event.target.value)}
                    className="w-full rounded-lg border border-rule bg-white px-3 py-2.5">
                    {STYLES.map(value => <option key={value} value={value}>{value}</option>)}
                  </select>
                </label>
                <label className="text-sm">
                  <span className="mb-2 block font-medium">Aspect ratio</span>
                  <select value={aspectRatio} onChange={event => setAspectRatio(event.target.value)}
                    className="w-full rounded-lg border border-rule bg-white px-3 py-2.5">
                    <option value="16:9">Landscape (16:9)</option>
                    <option value="9:16">Portrait (9:16)</option>
                    <option value="1:1">Square (1:1)</option>
                    <option value="4:3">Classic (4:3)</option>
                  </select>
                </label>
                <label className="text-sm">
                  <span className="mb-2 block font-medium">Resolution</span>
                  <select value={resolution} onChange={event => setResolution(event.target.value)}
                    className="w-full rounded-lg border border-rule bg-white px-3 py-2.5">
                    <option value="480p">480p (recommended for CPU)</option>
                    <option value="720p">720p</option>
                  </select>
                </label>
                <label className="text-sm">
                  <span className="mb-2 block font-medium">Duration</span>
                  <select value={durationSeconds} onChange={event => setDurationSeconds(Number(event.target.value))}
                    className="w-full rounded-lg border border-rule bg-white px-3 py-2.5">
                    {DURATIONS.map(value => <option key={value} value={value}>{formatDuration(value)}</option>)}
                  </select>
                </label>
              </div>

              <div className="flex flex-wrap items-center gap-5">
                <label className="flex items-center gap-2 text-sm">
                  <input type="checkbox" checked={narrationEnabled} onChange={event => setNarrationEnabled(event.target.checked)}
                    className="accent-patina" />
                  Local narration
                </label>
                <label className="flex items-center gap-2 text-sm">
                  <input type="checkbox" checked={subtitlesEnabled} onChange={event => setSubtitlesEnabled(event.target.checked)}
                    className="accent-patina" />
                  Burn in subtitles
                </label>
                <label className="flex items-center gap-2 text-sm text-ink-soft">
                  Seed
                  <input type="number" min={-1} step={1} value={seed} onChange={event => setSeed(Number(event.target.value))}
                    className="w-28 rounded-lg border border-rule px-3 py-2" />
                </label>
              </div>

              <div className="flex flex-wrap items-center gap-3">
                <input ref={fileRef} type="file" accept="image/jpeg,image/png,image/webp" className="sr-only"
                  aria-label="Upload a reference image" onChange={event => {
                    const file = event.target.files?.[0]
                    event.target.value = ''
                    if (file) attachImage(file)
                  }} />
                <button type="button" onClick={() => fileRef.current?.click()}
                  className="rounded-lg border border-rule px-4 py-2 text-sm hover:bg-mist">Add reference image</button>
                <span className="text-xs text-ink-soft">Optional visual reference, up to 10 MB.</span>
              </div>
              {imageDataUrl && (
                <div className="flex items-center gap-3 rounded-lg border border-rule p-2">
                  <img src={imageDataUrl} alt="Video reference" className="h-16 w-16 rounded object-cover" />
                  <span className="flex-1 text-sm text-ink-soft">Reference image attached</span>
                  <button type="button" onClick={() => setImageDataUrl(null)} className="px-3 py-2 text-sm hover:text-bronze">Remove</button>
                </div>
              )}
              {imageError && <p className="text-sm text-bronze" role="alert">{imageError}</p>}
              {error && <p className="text-sm text-bronze" role="alert">{error}</p>}
              <button type="submit" disabled={!prompt.trim() || creating || quota?.remainingVideos === 0}
                className="rounded-xl bg-patina px-6 py-3 text-sm font-semibold text-white hover:bg-patina-dark disabled:cursor-not-allowed disabled:opacity-40">
                {creating ? 'Adding to render queue…'
                  : generationMode === 'ai-video' ? 'Generate AI video' : 'Generate procedural animation'}
              </button>
            </form>

            <section className="mt-12" aria-labelledby="video-library-heading">
              <div className="mb-4 flex items-baseline justify-between gap-3">
                <h2 id="video-library-heading" className="font-display text-2xl font-semibold">My video library</h2>
                <button onClick={() => void refreshJobs()} className="text-sm text-patina-dark hover:underline">Refresh</button>
              </div>
              {libraryError && <p className="mb-3 text-sm text-bronze" role="alert">{libraryError}</p>}
              {loading ? <p className="text-sm text-ink-soft">Loading your videos…</p>
                : jobs.length === 0 ? <p className="rounded-xl border border-dashed border-rule p-8 text-center text-sm text-ink-soft">
                  Your generated videos will appear here.
                </p>
                : <div className="grid gap-5 md:grid-cols-2">
                  {jobs.map(job => (
                    <article key={job.jobId} className="overflow-hidden rounded-xl border border-rule bg-white">
                      {job.status === 'Completed' && job.videoId ? (
                        <video controls preload="metadata" src={`/api/video/${job.videoId}/file`} className="aspect-video w-full bg-ink" />
                      ) : (
                        <div className="flex aspect-video flex-col items-center justify-center gap-4 bg-ink px-6 text-center text-sm text-mist/80">
                          <span>{job.status === 'Queued' ? job.currentStage
                            : job.status === 'Processing' || job.status === 'Cancelling' ? job.currentStage
                            : job.status === 'Cancelled' ? 'Generation cancelled.'
                            : job.status === 'Expired' ? 'This MP4 was removed by the storage retention policy.'
                            : job.status === 'Failed' ? 'Video generation failed.'
                            : 'Video is not available.'}</span>
                          {ACTIVE_STATUSES.has(job.status) && (
                            <div className="w-full max-w-sm">
                              <div className="mb-1 flex justify-between text-xs"><span>{job.currentStage}</span><span>{job.progress}%</span></div>
                              <div role="progressbar" aria-label="Video generation progress" aria-valuemin={0} aria-valuemax={100}
                                aria-valuenow={Math.max(0, Math.min(100, job.progress))}
                                className="h-2 overflow-hidden rounded-full bg-white/20">
                                <div className="h-full rounded-full bg-patina" style={{ width: `${Math.max(0, Math.min(100, job.progress))}%` }} />
                              </div>
                            </div>
                          )}
                        </div>
                      )}
                      <div className="space-y-3 p-4">
                        <div className="flex items-center justify-between gap-3">
                          <span className={`rounded-full px-2.5 py-1 text-xs font-medium ${
                            job.status === 'Completed' ? 'bg-green-100 text-green-800'
                              : job.status === 'Failed' || job.status === 'Cancelled' ? 'bg-red-100 text-red-800'
                                : job.status === 'Expired' ? 'bg-slate-100 text-slate-700' : 'bg-amber-100 text-amber-800'
                          }`}>{job.status}</span>
                          <span className="text-xs text-ink-soft">
                            Programmatic animation · {job.style} · {formatDuration(job.durationSeconds)} · {job.resolution} · {job.aspectRatio}
                          </span>
                        </div>
                        <p className="line-clamp-3 whitespace-pre-wrap text-sm">{job.prompt}</p>
                        {job.error && <p className="text-sm text-bronze" role="alert">{job.error}</p>}
                        <div className="flex flex-wrap justify-end gap-3 border-t border-rule pt-3">
                          <button onClick={() => reuseJob(job)} className="text-sm text-ink-soft hover:text-patina-dark">Use prompt again</button>
                          {job.videoId && <a href={`/api/video/${job.videoId}/download`} className="text-sm font-medium text-patina-dark hover:underline">Download MP4</a>}
                          <button onClick={() => void deleteJob(job)} disabled={deletingId === job.jobId || job.status === 'Cancelling'}
                            className="text-sm text-ink-soft hover:text-bronze disabled:opacity-40">
                            {job.status === 'Cancelling' ? 'Cancelling…'
                              : deletingId === job.jobId ? 'Please wait…'
                              : ACTIVE_STATUSES.has(job.status) ? 'Cancel' : 'Delete'}
                          </button>
                        </div>
                      </div>
                    </article>
                  ))}
                </div>}
            </section>
      </>
    </div>
  )
}
