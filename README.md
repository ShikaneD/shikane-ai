# SHIKANE AI

**Intelligence. Creativity. Possibility.**

> Hello, I'm SHIKANE AI. Your intelligent assistant, ready to help you think, create, solve problems and explore ideas.

SHIKANE AI is an independent AI assistant with its own identity, personality and chat experience.
It is **one agent**. The language model behind it is a swappable provider (Groq to start), and the
assistant itself owns the conversations, context, system prompt and history.

```
User ──► ShikaneAI.Web (React) ──► ShikaneAI.Api (ASP.NET Core) ──► ILlmProvider ──► Groq
                                        │
                                        └──► SQL Server (conversations, messages)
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
   ASPNETCORE_ENVIRONMENT=Development dotnet run   # http://localhost:5080 (Swagger at /swagger)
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
Tables: `Conversations`, `Messages`.

## API
| Method | Route | Purpose |
|---|---|---|
| POST | `/api/chat` | Send text and optionally a JPEG, PNG, or WebP image (up to 10 MB). Streams SSE events: `meta`, `token`, `done`, `error` |
| GET | `/api/conversations` | List history |
| GET | `/api/conversations/{id}` | Load a conversation |
| DELETE | `/api/conversations/{id}` | Delete a conversation |
| GET | `/api/settings` | Provider, model and assistant info (never the key) |
| GET | `/api/health` | Health check |

## Configuration
`appsettings.json` → `Llm` section, or environment variables such as `Llm__ApiKey`, `Llm__Model`, and `Llm__VisionModel`. Image analysis uses Groq's `qwen/qwen3.8-27b` by default; set `GROQ_VISION_MODEL` when running with Docker Compose to override it.
To change provider, implement `ILlmProvider` (see `Services/GroqProvider.cs`) and register it in `Program.cs`.
The assistant's identity and personality live in `Services/SystemPrompt.cs`.
Optional web research uses Tavily. Set `TAVILY_API_KEY` in `.env` for Docker, or `Tavily__ApiKey` on the API server for local development. The chat composer enables **Search the web** when the key is configured; research answers include inline citation numbers and linked sources.

## Status and next steps
Working core: streaming chat, persistent history, branded UI, settings page, Docker, CI.
Not yet built: knowledge retrieval (RAG), tool calling, authentication, EF Core migrations
(the database is created with `EnsureCreated` on first start), automated tests.
