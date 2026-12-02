# SHIKANE AI

**Intelligence. Creativity. Possibility.**

> Hello, I'm SHIKANE AI. Your intelligent assistant, ready to help you think, create, solve problems and explore ideas.

SHIKANE AI is an independent AI-powered assistant and productivity workspace with its own identity, personality and conversational experience.

Built with **C#, ASP.NET Core, React, TypeScript and SQL Server**, SHIKANE AI combines AI-powered conversations, web research, conversation management and project organisation in one application.

The platform currently operates as **one AI agent**. Its language model is provider-based and configurable, with Groq serving as the initial inference provider. The assistant manages its own identity, system prompt, conversations, context and history.

Beyond conversational AI, SHIKANE AI is evolving into a workspace for organising AI-generated content and exploring creative AI capabilities.

## Architecture

```text
User
 │
 ▼
ShikaneAI.Web (React + TypeScript)
 │
 ▼
ShikaneAI.Api (ASP.NET Core 8)
 │
 ├── ILlmProvider ──────────► Groq
 │
 ├── TavilySearchProvider ──► Tavily Web Search
 │
 └── SQL Server
      ├── Conversations
      ├── Messages
      └── Projects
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

### AI conversations

- AI-powered conversational interface.
- Streaming AI responses.
- Custom assistant identity, personality and system prompt.
- Configurable LLM provider and model.
- Persistent conversations and message history.
- New conversation creation.
- Conversation history browsing.

### Conversation management

- Search conversation history by conversation title and message content.
- Pin important conversations for quick access.
- Assign conversations to projects.
- Organise conversations around projects.
- Persistent conversation storage using SQL Server.

### Project management

- Create projects directly within SHIKANE AI.
- Persist projects in the application.
- Pin projects for easier access.
- Assign existing conversations to projects.
- Organise related conversations into project workspaces.

### Artifacts

SHIKANE AI includes an Artifacts view that provides a dedicated place to access AI-generated responses from conversations.

The planned expanded Artifacts workspace aims to support:

- Creating artifacts from AI-generated responses.
- Creating and editing independent content.
- Saving and managing artifacts.
- Categorising and organising content.
- Linking artifacts to conversations and projects.
- Reusing AI-generated content across workflows.
- Version history and export capabilities.

*The expanded artifact-management functionality is currently under development.*

### Web research

- Optional web search through Tavily.
- Retrieval of relevant external search results.
- Retrieved information added to the LLM context.
- Source links and citations included in responses.

### Image analysis

- Image-analysis interface for working with visual content.

*The available image-analysis capabilities depend on the configured implementation and model support.*

### Creative AI workspace

SHIKANE AI includes an evolving Video Studio interface intended to support future AI-assisted video creation.

Planned capabilities include:

- Prompt-based video generation.
- Scene and storyboard creation.
- Video styles and visual direction.
- Narration and voiceover integration.
- Video editing and export workflows.

*Video Studio is a work in progress. A complete video-generation pipeline is not yet available.*

### Application infrastructure

- Responsive React frontend.
- ASP.NET Core API.
- SQL Server-backed persistence.
- Docker-based development and deployment infrastructure.
- GitHub Actions CI/CD workflows.
- GitHub Codespaces development environment.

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
- `Projects`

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

*Note: The table lists the previously documented endpoints. Project and other newer endpoints should be added after verifying their actual controller routes.*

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

- Streaming AI conversations.
- Persistent conversation history.
- React-based chat interface.
- Custom assistant identity and personality.
- Groq model integration.
- Configurable model settings.
- Tavily-powered web search.
- Retrieved source links and citations.
- SQL Server persistence.
- Conversation history search.
- New conversation creation.
- Project creation and persistence.
- Conversation-to-project assignment.
- Pinned conversations and projects.
- Artifacts view for accessing AI-generated responses.
- Docker-based infrastructure.
- GitHub Actions container publishing.
- GitHub Codespaces development environment.

### In progress

- Expanded Artifacts workspace.
- Artifact editing, saving and management.
- Artifact categorisation and organisation.
- Artifact version history.
- Video Studio and video-generation integration.

### Planned

- AI tool calling.
- Knowledge retrieval and RAG.
- Multi-agent orchestration.
- Authentication and user accounts.
- Automated backend and frontend tests.
- EF Core migrations.
- Additional model providers.
- Expanded agent capabilities.

---

## Screenshots

The following screenshots showcase the current application interface and its evolving capabilities.

### Core experience

**SHIKANE AI – Home**

<img width="1280" height="635" alt="shikane-ai-home" src="https://github.com/user-attachments/assets/0c35aeae-fb8f-4f84-b53f-4c663228eed5" />

**Image analysis**

<img width="1280" height="603" alt="shikane-ai-image-analysis" src="https://github.com/user-attachments/assets/384846a1-a1a8-4872-8e40-2c20a66f0b9b" />

### Productivity workspace

**Projects and Artifacts – Work in progress**

<img width="1280" height="606" alt="shikane-ai-projects-artifacts" src="https://github.com/user-attachments/assets/d8655c09-5799-431a-abca-1376826bf3a3" />

### AI-powered research

**Web search**

<img width="1280" height="598" alt="shikane-ai-web-search" src="https://github.com/user-attachments/assets/fecefb1a-25ae-4f57-8083-9c406d83e9f6" />

### Creative workspace

**Video Studio – Work in progress**

<img width="1280" height="597" alt="shikane-ai-video-studio" src="https://github.com/user-attachments/assets/8727ec0f-14cf-462b-b771-e836786f0bda" />

---

**SHIKANE AI — Intelligence. Creativity. Possibility.**
