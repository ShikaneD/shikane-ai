# SHIKANE AI

**Intelligence. Creativity. Possibility.**

> Hello, I'm SHIKANE AI. Your intelligent assistant, ready to help you think, create, solve problems and explore ideas.

SHIKANE AI is an independent AI assistant with its own identity, personality and chat experience.
It is **one agent**. The language model behind it is a swappable provider (Groq to start), and the
assistant itself owns the conversations, context, system prompt and history.

```
User ──► ShikaneAI.Web (React) ──► ShikaneAI.Api (ASP.NET Core) ──► ILlmProvider ──► Groq
                                        │
                                        └──► SQL Server (accounts, conversations, projects, video jobs)
                                                        │
                                                        └──► Local video storage
```

| Item | Value |
|---|---|
| Repository | `ShikaneAI` |
| Backend solution | `ShikaneAI` (`backend/ShikaneAI.sln`, project `ShikaneAI.Api`) |
| Frontend | `ShikaneAI.Web` |
| Browser title | SHIKANE AI – Intelligent Assistant |
| Containers | `shikane-ai-db`, `shikane-ai-api`, `shikane-ai-web` |

## Stack
C#, ASP.NET Core (.NET 8), Entity Framework Core, SQL Server, React 18, TypeScript, Vite, Tailwind CSS,
Docker, GitHub Actions. Inspect the database with DBeaver.

## Run with Docker
```bash
cp .env.example .env        # add your GROQ_API_KEY, TAVILY_API_KEY, and a strong SA_PASSWORD
docker compose up --build
```
Open http://localhost:8081. API and Swagger-free health check: http://localhost:5080/api/health.

## Run locally (development)
1. Start SQL Server only: `docker compose up db -d`
2. Put your secrets in user secrets (stored outside the repo, never committed):
   ```bash
   cd backend/ShikaneAI.Api
   dotnet user-secrets set "Llm:ApiKey" "your-groq-api-key"
   dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=ShikaneAI;User Id=sa;Password=YOUR_SA_PASSWORD;TrustServerCertificate=True"
   dotnet restore
   dotnet run   # http://localhost:5080 (Swagger at /swagger)
   ```
3. Frontend:
   ```bash
   cd frontend/ShikaneAI.Web
   npm install
   npm run dev         # http://localhost:5173, proxies /api to :5080
   ```

## Cloud development (GitHub Codespaces)
No local Docker needed. In GitHub: Code → Codespaces → Create codespace on main.
1. Before creating it, add Codespaces secrets (GitHub → Settings → Codespaces → Secrets), granting access to this repository:
   `GROQ_API_KEY`, `SA_PASSWORD`, and optionally `GROQ_MODEL` or `GROQ_VISION_MODEL`.
2. The container installs .NET 8, Node 20 and Docker, starts SQL Server, and stores the secrets as .NET user secrets.
3. Run the API (`cd backend/ShikaneAI.Api && dotnet run`) and the web app (`cd frontend/ShikaneAI.Web && npm run dev`) in two terminals, then open port 5173 from the Ports tab.
4. Keep forwarded ports **Private**. Stop the Codespace when you finish to save free hours.

## Publishing images (Docker Hub)
Pushing to `main` runs `.github/workflows/docker-publish.yml`, which builds and pushes to `shikanedev/shikane-ai`:
`api-latest`, `api-<commit>`, `web-latest`, `web-<commit>`.
Add two GitHub repository secrets first (Settings → Secrets and variables → Actions):
`DOCKERHUB_USERNAME` (`shikanedev`) and `DOCKERHUB_TOKEN` (a Docker Hub access token with Read & Write; never your password).
Docker Hub only stores images. Nothing is deployed anywhere.

## DBeaver
New connection → SQL Server → host `localhost`, port `1433`, user `sa`, your `SA_PASSWORD`,
database `ShikaneAI`. On the driver properties tab set `trustServerCertificate=true`.
Tables include `AspNetUsers` and the other ASP.NET Identity tables, `Conversations`, `Messages`, `Projects`, `VideoJobs`, `GeneratedVideos`, and `VideoQuotaReservations`. Existing `Artifacts`, `ArtifactVersions`, and `ConversationArtifacts` tables are preserved as legacy user data and are no longer mapped or exposed by the application.

## API
| Method | Route | Purpose |
|---|---|---|
| POST | `/api/chat` | Send text and optionally a JPEG, PNG, or WebP image (up to 10 MB). Streams SSE events: `meta`, `token`, `done`, `error` |
| GET | `/api/conversations` | List history |
| GET | `/api/conversations/{id}` | Load a conversation |
| DELETE | `/api/conversations/{id}` | Delete a conversation |
| POST | `/api/auth/register` | Register a local account (ASP.NET Core Identity) |
| POST | `/api/auth/login?useCookies=true` | Sign in with an HTTP-only cookie |
| POST | `/api/auth/logout` | Sign out |
| GET | `/api/auth/me` | Get the signed-in account |
| POST | `/api/video/generate` | Queue an authenticated video generation job |
| GET | `/api/video/capabilities` | Report genuine AI-video and procedural-renderer availability |
| GET | `/api/video/jobs/{jobId}` | Get owned job status and progress |
| DELETE | `/api/video/jobs/{jobId}` | Cancel an active job or remove a failed job |
| GET | `/api/video/history` | List the signed-in user's jobs |
| GET | `/api/video/quota` | Get the user's UTC-day quota |
| GET | `/api/video/{videoId}` | Get owned video metadata and playback links |
| GET | `/api/video/{videoId}/file` | Stream an owned MP4 for playback |
| GET | `/api/video/{videoId}/download` | Download an owned MP4 |
| DELETE | `/api/video/{videoId}` | Delete an owned video and its file |
| GET | `/api/settings` | Provider, model and assistant info (never the key) |
| GET | `/api/health` | Health check |

## Configuration
`appsettings.json` → `Llm` section, or environment variables such as `Llm__ApiKey`, `Llm__Model`, and `Llm__VisionModel`. Chat defaults to Groq's `openai/gpt-oss-120b`; Docker Compose accepts `GROQ_MODEL` to override it. The selected ID must be available to the configured key. Image analysis uses the configured `qwen/qwen3.8-27b` vision model; set `GROQ_VISION_MODEL` when running with Docker Compose to override it. Provider errors identify model-access, authentication, and rate-limit issues without returning API credentials.
To change provider, implement `ILlmProvider` (see `Services/GroqProvider.cs`) and register it in `Program.cs`.
The assistant's identity and personality live in `Services/SystemPrompt.cs`.
Optional web research uses Tavily. Set `TAVILY_API_KEY` in `.env` for Docker, or `Tavily__ApiKey` on the API server for local development. The chat composer enables **Search the web** when the key is configured; research answers include inline citation numbers and linked sources.

## Chat image generation
Chat separates image-generation requests from code, ordinary conversation, and video requests. `CloudflareWorkersAiImageGenerationProvider` uses Cloudflare Workers AI's `@cf/black-forest-labs/flux-1-schnell` model to return real JPEG image bytes. Successful images are saved with their owning chat message, displayed in that conversation, and downloadable. The current model supports text-to-image only; edits and variations are explicitly reported as unsupported rather than being represented as successful.

The provider is disabled by default. To enable it, set `CLOUDFLARE_IMAGE_GENERATION_ENABLED=true`, `CLOUDFLARE_WORKERS_FREE_PLAN_CONFIRMED=true`, `CLOUDFLARE_ACCOUNT_ID`, and `CLOUDFLARE_API_TOKEN` in the API environment (Docker Compose reads these from `.env`). The confirmation setting is required to avoid accidental activation; it does not remotely verify your account plan. Use a Cloudflare **Workers Free** account only: its documented 10,000-neuron daily allowance resets at 00:00 UTC, and free-plan requests fail after that allocation; Workers Paid charges for excess use. Do not configure this integration on a paid account if avoiding all charges. The Workers AI REST API requires a Cloudflare account ID and API token with Workers AI permissions. The reviewed documentation does not specify whether account signup requires a payment card.

Cloudflare documents 720 text-to-image requests per minute and prices FLUX.1 Schnell at 4.8 neurons per 512×512 tile plus 9.6 neurons per step ([pricing](https://developers.cloudflare.com/workers-ai/platform/pricing/), [limits](https://developers.cloudflare.com/workers-ai/platform/limits/), [REST API](https://developers.cloudflare.com/workers-ai/get-started/rest-api/)). The [model card](https://huggingface.co/black-forest-labs/FLUX.1-schnell) identifies the weights as Apache-2.0 licensed for commercial use; comply with its out-of-scope restrictions and Cloudflare's applicable terms. The server-side image provider is registered but remains disabled in this deployment because no Cloudflare credentials are configured. No provider request, billing setup, or paid call has been made. Uploaded-image analysis remains a separate vision feature.

Provider review: Cloudflare Workers AI is the recommended option because it documents recurring free inference allocation and serves actual image bytes via REST. Hugging Face [Inference Providers pricing](https://huggingface.co/docs/inference-providers/en/pricing) has no free-user credits; its [ZeroGPU Spaces](https://huggingface.co/docs/hub/spaces-zerogpu) offer only five GPU minutes per day to a free account. Stability AI's 25 credits are introductory, not recurring ([pricing](https://docs.stability.ai/pricing)); Google Gemini image models list no free tier ([Nano Banana 2.1 pricing](https://aistudio.google.com/docs/models/gemini-nano-banana-2.1)); Replicate and fal.ai bill image inference by output/compute ([Replicate](https://replicate.com/pricing), [fal](https://fal.ai/pricing)). Those services were not activated or called.

The former Artifacts UI, chat attachment/save controls, API routes, service, and EF entity mappings have been removed. Existing artifact tables and content rows are preserved; the model-removal migration intentionally performs no table drops (the earlier ownership migration may add nullable owner columns). Fresh databases no longer create artifact tables. Remove or migrate legacy rows only after an explicit retention decision.

The API initializes new databases with EF Core and applies versioned EF migrations at startup. Existing installations are upgraded with the idempotent legacy-schema bootstrap followed by the ownership migration; startup retries transient SQL Server failures and logs the final error clearly.

## Accounts and authentication
The entire workspace uses one local ASP.NET Core Identity account stored in the existing SQL Server. Unauthenticated visitors are routed to the shared sign-in/register page; a successful sign-in grants access to chat, conversations, projects, pins, settings, and Video Studio. Identity applies secure password hashing, a 12-character minimum password policy, unique email addresses, lockout after repeated failed sign-in attempts, and rate-limited account endpoints. Sign-in uses an HTTP-only, SameSite=Lax cookie; no password or token is stored in browser localStorage and no paid identity provider is required.

All application APIs except the health check and public Identity registration/sign-in endpoints require authentication. Conversations, messages, projects, videos and quotas are scoped to the signed-in Identity ID. API operations return not found for another user's records. Existing pre-authentication conversations, projects, messages, artifacts and artifact links are migrated with a nullable owner and remain unassigned/inaccessible; they are not silently attributed to the first new account. Retained legacy artifact data is not exposed by the current application.

The authentication endpoints are separate from workspace endpoints so an OIDC scheme can be introduced later. Compose persists Data Protection keys in `shikane-ai-auth-keys`; retain that volume to keep login cookies valid across container restarts. Account registration is open by default; deploy behind HTTPS and apply any desired account-registration policy at the edge.

## Self-hosted Video Studio
The Video Studio no longer calls a public video-generation provider. Authenticated users can queue up to 10 accepted generations per UTC calendar day. A SQL Server application lock serializes quota reservations and global queue admission; each reservation is released if rendering fails or is cancelled, and successful generations remain charged for the day even if the user later deletes the MP4. The UI displays progress/stages, quota, preview, download, cancellation, and per-account history.

The available **Programmatic animation** mode creates vector-style scenes locally with FFmpeg (animated geometric layers, typography, palette/style variations, and transitions). Optional reference images are composed locally. Narration uses the offline `espeak-ng` executable; subtitles are burned into the final video. This CPU-compatible renderer is **not genuine AI-generated video**. Video Studio queries `/api/video/capabilities` and labels the mode accordingly. Genuine AI-video requests are rejected with HTTP 503 unless a real provider is configured; they do not create fake jobs or consume quota. `IVideoGenerationProvider` defines the asynchronous submission, status/progress, download, and cancellation boundary for a future genuine provider, but no provider implementation is currently installed.

Videos may be 1–290 seconds, at 480p or 720p, in landscape, portrait, square, or classic aspect ratios. Rendering runs in a persistent SQL-backed worker queue. The default queue capacity is 100 with one concurrent render. Queue capacity is limited to 1–1,000 and concurrency to 1–8; invalid renderer settings fail application startup rather than being silently clamped. A full queue returns HTTP 503; unsupported duration, style, or resolution is rejected before quota reservation. Configure `VideoGeneration__QueueCapacity`, `VideoGeneration__MaxConcurrentJobs`, `VideoGeneration__JobTimeoutMinutes`, `VideoGeneration__MaxRenderAttempts`, `VideoGeneration__FramesPerSecond`, `VideoGeneration__MaxVideoBytes`, `VideoGeneration__ReferenceImageValidationTimeoutSeconds`, `VideoGeneration__StoragePath`, `VideoGeneration__FfmpegPath`, `VideoGeneration__FfprobePath`, `VideoGeneration__EspeakPath`, and `VideoGeneration__FontPath`. Docker installs FFmpeg, ffprobe, espeak-ng, and DejaVu fonts in the API image. Mount persistent storage for `/app/videos` and `/app/keys`; the existing Compose volumes do this.

`VideoGeneration__StorageRetentionDays` configures automatic MP4 retention; `0` disables it (the default). When enabled, expired MP4 files and metadata are removed on the configured `VideoGeneration__StorageCleanupIntervalHours` interval, while the completed job remains in history as `Expired` and its successful daily quota reservation remains charged. Failed jobs and owner-cancelled jobs release reservations. On startup, interrupted renders are requeued, pending cancellation requests are finalized, and abandoned working directories are cleaned up.

No GPU is needed for programmatic animation. CPU capacity affects render time substantially: a 290-second 720p render may take a long time and use significant disk and CPU. Start with 480p and one concurrent render; increase concurrency only after sizing the host. Genuine open-weight video models require separate GPU infrastructure and model weights; neither is bundled or silently downloaded. The API worker currently assumes one backend replica; keep `api` at one replica unless a distributed worker lease is added.

An investigated self-hosted genuine-video option is [Wan2.2](https://github.com/Wan-Video/Wan2.2). Its upstream README describes the TI2V-5B model as supporting 720p at 24 fps and requires at least 24 GB of GPU VRAM for its documented single-GPU setup; the T2V-A14B example calls for at least 80 GB VRAM. The model weights are downloadable rather than a per-generation API, but hardware purchase/rental, electricity, model storage, and operating costs still apply. The current development host has no visible NVIDIA GPU, two CPUs, and about 8 GB of system RAM, so it cannot run this pipeline. Generating a 290-second production from shorter model outputs would also require a separate scene-continuity, polling, retry, and assembly implementation. No hosted video-generation service or paid video API is configured or enabled.

Pre-authentication video jobs cannot be safely assigned to newly created accounts. Existing legacy video rows/files are not exposed through the owner-scoped API; completed legacy files are left untouched for an administrator to archive or remove from the old video storage directory.

## Status and next steps
Working core: streaming chat, persistent history, projects, application-wide local account sign-in and ownership isolation, owner-scoped video jobs/quota, local animated MP4 rendering, branded UI, Docker, and CI.
Not yet built: knowledge retrieval (RAG), tool calling, and cinematic AI-video rendering.
