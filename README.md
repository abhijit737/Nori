# Nori — AI-Powered Application Builder

<p align="left">
  <img src="frontend/public/nori-logo.svg" alt="Nori logo" height="44" />
</p>

**Nori** is a Lovable-like AI application builder that takes a plain-language requirement through three explicit stages:

1. **Stage 1 — Understand the Requirement:** Analyze the prompt with Google Gemini, ask clarifying questions for ambiguities, generate an editable JSON specification, and **require explicit confirmation** before code generation.
2. **Stage 2 — Working Prototype:** Generate runnable React + Vite + Tailwind CSS source files, validate paths, build outside the ASP.NET Core process, display the source in **Monaco Editor** alongside a **live preview iframe**, and support iterative **follow-up prompts** with version preservation on failure.
3. **Stage 3 — Enterprise-Grade Upgrade:** A distinct workflow that generates a separated `frontend/` + `backend/` (ASP.NET Core 8 + PostgreSQL/Npgsql EF Core + JWT Bearer + RBAC policy + `AuditLog` + structured logging + centralized error handling), `docs/openapi.yaml`, starter xUnit test, GitHub Actions CI, `docker-compose.yml`, security secret-scan report, and a downloadable ZIP package.

---

## Tech Stack

| Layer | Technology |
| --- | --- |
| **Frontend** | React 18, Vite 5, TypeScript, Tailwind CSS, Axios, Monaco Editor (`@monaco-editor/react`), React Router 6 |
| **Backend** | ASP.NET Core 8 Web API (C#), Modular Monolith, Swagger/OpenAPI |
| **Database** | PostgreSQL via Entity Framework Core (`Npgsql.EntityFrameworkCore.PostgreSQL`), with optional explicit `Database:UseInMemoryFallback=true` for local dev without Postgres |
| **Security** | JWT Bearer Authentication + BCrypt password hashing |
| **AI** | Google Gemini REST API (`gemini-2.0-flash` configurable via `GEMINI_API_KEY` / `Gemini:Model`) |
| **Runner** | Isolated local Vite subprocess fallback (`LocalFallback`) with timeouts & path-traversal protection (Docker adapter detection built in) |

---

## Prerequisites

- **.NET 8 SDK** (repo pins `8.0.101` via `global.json` with `rollForward: latestFeature`)
- **Node.js 20+** and **npm**
- **PostgreSQL 15+** (optional for quick local dev since `appsettings.Development.json` enables `Database:UseInMemoryFallback=true` with a startup warning)
- **Google Gemini API Key** (`GEMINI_API_KEY`) for live Stage 1/2 AI generation
- **Docker** (optional — if not installed, Nori automatically uses its `LocalFallback` subprocess runner)

---

## Configuration

### 1. Gemini API Key (Required for live AI calls)
Never commit API keys or put them in the frontend. Set either an environment variable or .NET User Secrets:

```powershell
# Option A: Environment variable (current PowerShell session)
$env:GEMINI_API_KEY = "YOUR_GEMINI_API_KEY"
$env:GEMINI_MODEL = "gemini-2.0-flash"

# Option B: .NET User Secrets (persisted locally outside the repo)
dotnet user-secrets init --project backend/Nori.Api
dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY" --project backend/Nori.Api
```

> If `GEMINI_API_KEY` is not set, Nori **honestly reports** `aiConfigured: false` in the UI banner and returns `503 Service Unavailable` with setup instructions instead of faking AI output.

### 2. PostgreSQL Database & EF Core Migrations
For real persistence, set `Database:UseInMemoryFallback` to `false` in `backend/Nori.Api/appsettings.Development.json`, update `ConnectionStrings:DefaultConnection`, and run:

```powershell
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate --project backend/Nori.Api
dotnet ef database update --project backend/Nori.Api
```

---

## Running Nori Locally

### Terminal 1 — ASP.NET Core Backend
```powershell
dotnet run --project backend/Nori.Api --urls http://localhost:5000
```
- Swagger UI: `http://localhost:5000/swagger`
- Health check: `http://localhost:5000/health`
- System status: `http://localhost:5000/api/system/status`

### Terminal 2 — React Frontend
```powershell
cd frontend
npm install
npm run dev
```
- Nori UI: `http://localhost:5173`

---

## Demo Walkthrough (3 Stages)

1. Open `http://localhost:5173` → click **New Project**.
2. Keep the sample **Employee Management System** prompt → click **Create Project & Start Stage 1**.
3. **Stage 1:** Click **Analyze Requirement** → answer Gemini's clarifying questions → click **Save Answers & Generate Specification** → inspect/edit the JSON in Monaco → click **Confirm Specification**.
4. **Stage 2:** Switch to **3. Code & Live Preview** → click **Generate Application** → inspect generated files in Monaco on the left and interact with the live app in the iframe on the right.
5. **Follow-up change:** In the chat bar, send:
   `"Add a department filter dropdown and employee count summary to the dashboard."`
   Verify a new version (`v2`) builds and reloads the live preview (and that a failed build restores the previous working version).
6. **Stage 3:** Click **Upgrade to Enterprise** → **Run Enterprise Upgrade** → review the implemented vs. scaffolded checklist, security findings, and disclaimer → click **Download ZIP**.

---

## Repository Layout

```text
d:\Nori\
├── global.json                              # Pins .NET 8 SDK
├── Nori.sln                                 # .NET solution
├── backend/Nori.Api/                        # ASP.NET Core 8 Web API
│   ├── Domain/Entities.cs                   # User, Project, Conversation, Specification, GeneratedFile, BuildHistory, ProjectVersion, UpgradeHistory, AuditLog
│   ├── Infrastructure/NoriDbContext.cs      # EF Core PostgreSQL DbContext
│   ├── Infrastructure/GeminiAiService.cs    # Real Gemini REST API integration
│   ├── Infrastructure/AppExecutionService.cs # Isolated Vite build & preview runner
│   ├── Infrastructure/PathSecurity.cs       # Path traversal & extension allowlist guard
│   ├── Application/Dtos.cs                  # Typed API DTOs
│   ├── Application/JwtTokenService.cs       # JWT token signing
│   ├── Application/EnterpriseUpgradeService.cs # Stage 3 generator & ZIP packager
│   └── Controllers/                         # Auth, System, Workflow REST APIs
├── frontend/                                # React + Vite + TS + Tailwind + Monaco UI
│   └── public/                              # nori-logo.svg & favicon.svg
├── templates/react-vite-starter/            # Verified base template & cached node_modules
├── samples/
│   ├── employee-management/                 # Complete sample generated React app
│   └── employee-management-enterprise/      # Enterprise upgrade sample overview
└── docs/DEVELOPMENT_REPORT.md               # Candid Strategy, Thought Process & Issues report
```
