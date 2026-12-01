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
cp .env.example .env        # add your GROQ_API_KEY and a strong SA_PASSWORD
docker compose up --build
```
Open http://localhost:8081. API and Swagger-free health check: http://localhost:5080/api/health.

## Run locally (development)
1. Start SQL Server only: `docker compose up db -d`
2. Put your key in user secrets (keeps it out of git):
   ```bash
   cd backend/ShikaneAI.Api
   dotnet user-secrets init
   dotnet user-secrets set "Llm:ApiKey" "your-groq-api-key"
   dotnet run          # http://localhost:5080  (Swagger at /swagger)
   ```
   If you changed `SA_PASSWORD`, update `ConnectionStrings:Default` to match.
3. Frontend:
   ```bash
   cd frontend/ShikaneAI.Web
   npm install
   npm run dev         # http://localhost:5173, proxies /api to :5080
   ```

## DBeaver
New connection → SQL Server → host `localhost`, port `1433`, user `sa`, your `SA_PASSWORD`,
database `ShikaneAI`. On the driver properties tab set `trustServerCertificate=true`.
Tables: `Conversations`, `Messages`.

## API
| Method | Route | Purpose |
|---|---|---|
| POST | `/api/chat` | Send a message. Streams SSE events: `meta`, `token`, `done`, `error` |
| GET | `/api/conversations` | List history |
| GET | `/api/conversations/{id}` | Load a conversation |
| DELETE | `/api/conversations/{id}` | Delete a conversation |
| GET | `/api/settings` | Provider, model and assistant info (never the key) |
| GET | `/api/health` | Health check |

## Configuration
`appsettings.json` → `Llm` section, or environment variables such as `Llm__ApiKey`, `Llm__Model`.
To change provider, implement `ILlmProvider` (see `Services/GroqProvider.cs`) and register it in `Program.cs`.
The assistant's identity and personality live in `Services/SystemPrompt.cs`.

## Status and next steps
Working core: streaming chat, persistent history, branded UI, settings page, Docker, CI.
Not yet built: tool calling, knowledge retrieval (RAG), authentication, EF Core migrations
(the database is created with `EnsureCreated` on first start), automated tests.
