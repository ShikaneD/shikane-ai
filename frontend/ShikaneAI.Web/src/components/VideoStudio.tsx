import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { api, type VideoJob } from '../api'
import { readImageFile } from '../imageUtils'

const STYLES = ['2D', '3D', 'Cartoon', 'Anime', 'Cinematic', 'Realistic']
const ACTIVE_STATUSES = new Set(['Queued', 'Processing'])

export default function VideoStudio() {
  const [jobs, setJobs] = useState<VideoJob[]>([])
  const [prompt, setPrompt] = useState('')
  const [style, setStyle] = useState('Cinematic')
  const [aspectRatio, setAspectRatio] = useState('16:9')
  const [resolution, setResolution] = useState('720p')
  const [durationSeconds, setDurationSeconds] = useState(3)
  const [seed, setSeed] = useState(-1)
  const [imageDataUrl, setImageDataUrl] = useState<string | null>(null)
  const [imageError, setImageError] = useState('')
  const [allowPublicSpace, setAllowPublicSpace] = useState(false)
  const [loading, setLoading] = useState(true)
  const [creating, setCreating] = useState(false)
  const [deletingId, setDeletingId] = useState<string | null>(null)
  const [error, setError] = useState('')
  const [libraryError, setLibraryError] = useState('')
  const fileRef = useRef<HTMLInputElement>(null)

  const refreshJobs = useCallback(async () => {
    try {
      setJobs(await api.videos())
      setLibraryError('')
    } catch (reason) {
      setLibraryError(reason instanceof Error ? reason.message : 'Could not load the video library.')
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => { void refreshJobs() }, [refreshJobs])

  useEffect(() => {
    if (!jobs.some(job => ACTIVE_STATUSES.has(job.status))) return
    const timer = window.setInterval(() => { void refreshJobs() }, 3000)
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
    if (!allowPublicSpace || !prompt.trim() || creating) return
    setCreating(true)
    setError('')
    try {
      await api.createVideo({
        prompt: prompt.trim(),
        style,
        aspectRatio,
        resolution,
        durationSeconds,
        seed,
        imageDataUrl,
        allowPublicSpace,
      })
      setAllowPublicSpace(false)
      setImageDataUrl(null)
      await refreshJobs()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not queue the video.')
    } finally {
      setCreating(false)
    }
  }

  const deleteJob = async (job: VideoJob) => {
    setDeletingId(job.id)
    setError('')
    try {
      await api.removeVideo(job.id)
      setJobs(current => current.filter(item => item.id !== job.id))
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
    setImageDataUrl(null)
    setImageError('')
    window.scrollTo({ top: 0, behavior: 'smooth' })
  }

  return (
    <div className="mx-auto w-full max-w-6xl px-5 py-8 md:px-8">
      <header className="mb-8">
        <p className="text-sm font-semibold uppercase tracking-[0.18em] text-patina-dark">Creative studio</p>
        <h1 className="mt-2 font-display text-3xl font-semibold">AI Video Studio</h1>
        <p className="mt-2 max-w-3xl text-ink-soft">
          Create a short animated clip from a description, optionally guided by an image. This first version generates one scene at a time.
        </p>
      </header>

      <div className="mb-8 rounded-xl border border-rule bg-white p-4 text-sm text-ink-soft">
        Storyboards, multi-scene editing, voiceovers, music, sound effects, subtitles and transitions are not available in this first version.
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
            <span className="mb-2 block font-medium">Visual style</span>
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
              <option value="720p">720p</option>
              <option value="480p">480p</option>
            </select>
          </label>
          <label className="text-sm">
            <span className="mb-2 block font-medium">Duration</span>
            <select value={durationSeconds} onChange={event => setDurationSeconds(Number(event.target.value))}
              className="w-full rounded-lg border border-rule bg-white px-3 py-2.5">
              {[1, 2, 3, 4, 5, 6].map(value => <option key={value} value={value}>{value} seconds</option>)}
            </select>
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
          <label className="flex items-center gap-2 text-sm text-ink-soft">
            Random seed
            <input type="number" min={-1} step={1} value={seed} onChange={event => setSeed(Number(event.target.value))}
              className="w-28 rounded-lg border border-rule px-3 py-2" />
          </label>
          <span className="text-xs text-ink-soft">Paste an image into the prompt box, or choose one. Maximum 10 MB.</span>
        </div>
        {imageDataUrl && (
          <div className="flex items-center gap-3 rounded-lg border border-rule p-2">
            <img src={imageDataUrl} alt="Video reference" className="h-16 w-16 rounded object-cover" />
            <span className="flex-1 text-sm text-ink-soft">Reference image attached</span>
            <button type="button" onClick={() => setImageDataUrl(null)} className="px-3 py-2 text-sm hover:text-bronze">Remove</button>
          </div>
        )}
        {imageError && <p className="text-sm text-bronze" role="alert">{imageError}</p>}

        <div className="rounded-xl border border-amber-300 bg-amber-50 p-4">
          <label className="flex cursor-pointer items-start gap-3 text-sm">
            <input type="checkbox" checked={allowPublicSpace} onChange={event => setAllowPublicSpace(event.target.checked)}
              className="mt-0.5 accent-patina" />
            <span>
              I agree to send this prompt{imageDataUrl ? ' and reference image' : ''} to the community-hosted{' '}
              <a href="https://huggingface.co/spaces/OpenKing/wan2-video-generation" target="_blank" rel="noreferrer"
                className="font-medium underline">OpenKing Hugging Face Space</a> for generation. The data leaves my server; I will not send sensitive or private media.
            </span>
          </label>
          <p className="ml-7 mt-2 text-xs text-ink-soft">
            Public generation is opt-in for every clip. Private ComfyUI generation is not configured in this first version; provider availability and queue times vary.
          </p>
        </div>

        {error && <p className="text-sm text-bronze" role="alert">{error}</p>}
        <button type="submit" disabled={!prompt.trim() || !allowPublicSpace || creating}
          className="rounded-xl bg-patina px-6 py-3 text-sm font-semibold text-white hover:bg-patina-dark disabled:cursor-not-allowed disabled:opacity-40">
          {creating ? 'Adding to queue…' : 'Generate video'}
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
              <article key={job.id} className="overflow-hidden rounded-xl border border-rule bg-white">
                {job.status === 'Completed' && job.fileUrl ? (
                  <video controls preload="metadata" src={job.fileUrl} className="aspect-video w-full bg-ink" />
                ) : (
                  <div className="flex aspect-video items-center justify-center bg-ink-soft px-6 text-center text-sm text-mist/80">
                    {job.status === 'Queued' ? 'Waiting in the generation queue…'
                      : job.status === 'Processing' ? 'Generating your clip. This may take several minutes…'
                      : 'Video generation failed.'}
                  </div>
                )}
                <div className="space-y-3 p-4">
                  <div className="flex items-center justify-between gap-3">
                    <span className={`rounded-full px-2.5 py-1 text-xs font-medium ${
                      job.status === 'Completed' ? 'bg-green-100 text-green-800'
                        : job.status === 'Failed' ? 'bg-red-100 text-red-800' : 'bg-amber-100 text-amber-800'
                    }`}>{job.status}</span>
                    <span className="text-xs text-ink-soft">
                      {job.style} · {job.durationSeconds}s · {job.resolution} · {job.aspectRatio}
                    </span>
                  </div>
                  <p className="line-clamp-3 whitespace-pre-wrap text-sm">{job.prompt}</p>
                  {job.error && <p className="text-sm text-bronze" role="alert">{job.error}</p>}
                  <div className="flex flex-wrap justify-end gap-3 border-t border-rule pt-3">
                    <button onClick={() => reuseJob(job)} className="text-sm text-ink-soft hover:text-patina-dark">Use prompt again</button>
                    {job.fileUrl && <a href={job.fileUrl} download className="text-sm font-medium text-patina-dark hover:underline">Download MP4</a>}
                    <button onClick={() => void deleteJob(job)} disabled={deletingId === job.id || job.status === 'Processing'}
                      className="text-sm text-ink-soft hover:text-bronze disabled:opacity-40">
                      {deletingId === job.id ? 'Removing…' : 'Delete'}
                    </button>
                  </div>
                </div>
              </article>
            ))}
          </div>}
      </section>
    </div>
  )
}
