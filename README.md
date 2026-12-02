# SHIKANE AI

**Intelligence. Creativity. Possibility.**

> Hello, I'm SHIKANE AI. Your intelligent assistant, ready to help you think, create, solve problems and explore ideas.

SHIKANE AI is an independent AI assistant with its own identity, personality and chat experience. It is currently **one AI agent**. The language model is a swappable provider (Groq to start), while the assistant itself owns the conversations, context, system prompt and history.

SHIKANE AI also supports optional web search through Tavily, allowing it to retrieve external information and use sources when responding to research queries.

## Architecture

```text
User
 │
 ▼
ShikaneAI.Web (React + TypeScript)
 │
 ▼
ShikaneAI.Api (ASP.NET Core)
 │
 ├── ILlmProvider ──► Groq
 │
 ├── TavilySearchProvider ──► Tavily Web Search
 │
 └── SQL Server
      └── Conversations and Messages
```

| Item | Value |
|---|---|
| Repository | `ShikaneAI` |
| Backend solution | `backend/ShikaneAI.sln` |
| Backend project | `ShikaneAI.Api` |
| Frontend | `ShikaneAI.Web` |
| Browser title | SHIKANE AI – Intelligent Assistant |
| Containers | `shikane-ai-db`, `shikane-ai-api`, `shikane-ai-web` |

## Technology stack

- **Backend:** C#, ASP.NET Core 8, Entity Framework Core
- **Frontend:** React 18, TypeScript, Vite, Tailwind CSS
- **Database:** Microsoft SQL Server
- **AI inference:** Groq API
- **Web search:** Tavily API
- **Infrastructure:** Docker, Docker Compose
- **CI/CD:** GitHub Actions
- **Database inspection:** DBeaver

## Features

- AI-powered conversational interface
- Streaming AI responses
- Persistent conversations and message history
- Configurable LLM provider and model
- Custom assistant identity and system prompt
- Optional web search using Tavily
- Retrieved web sources included in responses
- Source links and citations
- Responsive React frontend
- SQL Server-backed conversation persistence

## Run with Docker

Copy the example environment file:

```bash
cp .env.example .env
```

Configure the required environment variables in `.env`, including your Groq API key and a strong SQL Server password.

Start the application:

```bash
docker compose up --build
```

Open the frontend:

http://localhost:8081

API health check:

http://localhost:5080/api/health

For web search through Docker, ensure the API container is configured to receive `Tavily__ApiKey` as an environment variable.

## Run locally (development)

### 1. Start SQL Server

```bash
docker compose up db -d
```

### 2. Configure backend secrets

Navigate to the API project:

```bash
cd backend/ShikaneAI.Api
```

Configure your Groq API key:

```bash
dotnet user-secrets set "Llm:ApiKey" "YOUR_GROQ_API_KEY"
```

Configure your SQL Server connection string:

```bash
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=ShikaneAI;User Id=sa;Password=YOUR_SA_PASSWORD;TrustServerCertificate=True"
```

For web search, configure your Tavily API key:

```bash
dotnet user-secrets set "Tavily:ApiKey" "YOUR_TAVILY_API_KEY"
```

Run the backend:

```bash
dotnet run --urls http://0.0.0.0:5080
```

API: http://localhost:5080

Swagger: http://localhost:5080/swagger

### 3. Start the frontend

Open a second terminal:

```bash
cd frontend/ShikaneAI.Web
npm install
npm run dev
```

Frontend: http://localhost:5173

The frontend proxies API requests to port `5080`.

## Cloud development (GitHub Codespaces)

GitHub Codespaces provides a cloud development environment with .NET, Node.js and Docker.

### 1. Configure Codespaces secrets

Before creating the Codespace, configure these repository secrets under:

GitHub → Settings → Secrets and variables → Codespaces

| Secret | Purpose |
|---|---|
| `GROQ_API_KEY` | Groq model access |
| `SA_PASSWORD` | SQL Server authentication |
| `TAVILY_API_KEY` | Tavily web search |
| `GROQ_MODEL` | Optional Groq model override |

Grant the secrets access to this repository.

### 2. Create the Codespace

Go to the repository:

Code → Codespaces → Create codespace.

The development container installs the required tools, starts SQL Server and configures the available secrets as .NET user secrets.

### 3. Start the backend

In the first terminal:

```bash
cd /workspaces/shikane-ai
dotnet run --project backend/ShikaneAI.Api --urls http://0.0.0.0:5080
```

### 4. Start the frontend

Open a second terminal:

```bash
cd /workspaces/shikane-ai/frontend/ShikaneAI.Web
npm install
npm run dev -- --host 0.0.0.0
```

### 5. Open the application

Open the **Ports** tab in VS Code.

Find port `5173` and select **Open in Browser**.

The backend runs on port `5080`.

Keep forwarded ports private unless you intentionally need to share the application.

Stop the Codespace when finished to conserve usage hours.

## Web search

SHIKANE AI integrates with Tavily for external web search.

When web search is enabled in the chat interface:

1. The backend sends the user's query to Tavily.
2. Tavily returns relevant search results.
3. The application adds the retrieved source information to the LLM context.
4. The model generates a response using the retrieved information.
5. The application appends source links to the response.

The Tavily API key is configured using:

```text
Tavily:ApiKey
```

For Codespaces, the repository secret is:

```text
TAVILY_API_KEY
```

Web search is optional. Normal AI conversations can still work without it.

## Publishing images (Docker Hub)

Pushing to `main` runs:

`.github/workflows/docker-publish.yml`

Images are published to:

`shikanedev/shikane-ai`

Published tags include:

- `api-latest`
- `api-<commit>`
- `web-latest`
- `web-<commit>`

Configure these GitHub Actions repository secrets:

| Secret | Purpose |
|---|---|
| `DOCKERHUB_USERNAME` | Docker Hub username (`shikanedev`) |
| `DOCKERHUB_TOKEN` | Docker Hub access token with Read & Write permissions |

Docker Hub stores container images. Publishing images does not automatically deploy the application.

## DBeaver

Create a new SQL Server connection:

| Setting | Value |
|---|---|
| Host | `localhost` |
| Port | `1433` |
| Username | `sa` |
| Password | Your configured `SA_PASSWORD` |
| Database | `ShikaneAI` |

Set the driver property:

```text
trustServerCertificate=true
```

Main tables:

- `Conversations`
- `Messages`

## API endpoints

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/chat` | Send a message and receive streamed SSE events |
| GET | `/api/conversations` | List conversation history |
| GET | `/api/conversations/{id}` | Load a conversation |
| DELETE | `/api/conversations/{id}` | Delete a conversation |
| GET | `/api/settings` | Get assistant and provider configuration |
| GET | `/api/health` | Health check |

Chat streaming events:

- `meta`
- `token`
- `done`
- `error`

## Configuration

LLM configuration is managed through the `Llm` section in `appsettings.json` or environment variables.

Examples:

```text
Llm__ApiKey
Llm__Model
Llm__Provider
```

Web search configuration:

```text
Tavily__ApiKey
```

To change the language model provider, implement `ILlmProvider` and register the implementation in `Program.cs`.

The assistant's identity, personality and behavioural instructions are maintained in:

`Services/SystemPrompt.cs`

## Project status

### Working

- Streaming AI conversations
- Persistent conversation history
- React-based chat interface
- Custom assistant identity and personality
- Groq model integration
- Configurable model settings
- Tavily-powered web search
- Retrieved source links and citations
- SQL Server persistence
- Docker-based infrastructure
- GitHub Actions container publishing
- GitHub Codespaces development environment

### Planned

- AI tool calling
- Knowledge retrieval and RAG
- Multi-agent orchestration
- Authentication and user accounts
- Automated backend and frontend tests
- EF Core migrations
- Additional model providers
- Expanded agent capabilities

---

### Screenshots
- shikane-ai-home
<img width="1280" height="635" alt="shikane-ai-home" src="https://github.com/user-attachments/assets/0c35aeae-fb8f-4f84-b53f-4c663228eed5" />

--


**SHIKANE AI — Intelligence. Creativity. Possibility.**
