# Nori — AI-Powered Application Builder

<p align="left">
  <img src="frontend/public/nori-logo.svg" alt="Nori logo" height="44" />
</p>

**Nori** is a Lovable-like AI application builder that takes a plain-language idea through three explicit stages:

1. **Stage 1 — Understand the Requirement:** Analyze the prompt with AI, ask **business-focused** clarifying questions (no technical jargon like auth methods, stacks, or databases) with **multi-select option chips**, present a clean human-readable Specification Summary (no raw JSON exposed), and **require explicit confirmation** before anything is built.
2. **Stage 2 — Working Prototype:** Generate runnable React + Vite + Tailwind CSS source files, validate paths against traversal, build outside the ASP.NET Core process, display code in **Monaco Editor** alongside a **live preview iframe**, and support iterative **follow-up prompts** with automatic version preservation on build failure.
3. **Stage 3 — Enterprise-Grade Upgrade:** A distinct workflow generating a separated `frontend/` (with `Dockerfile` and template skeleton) + `backend/` (ASP.NET Core + PostgreSQL/Npgsql EF Core + JWT Bearer + RBAC policy + `AuditLog` + structured JSON logging + centralized error handling), `docs/openapi.yaml`, runnable xUnit test project (`tests/Enterprise.Tests.csproj`), GitHub Actions CI (`dotnet test` + `npm audit`), `docker-compose.yml`, `.env.example`, secret-scan & input-validation report, and a disk-streamed downloadable ZIP package.

---

## Live Deployment

| Component | Host | URL |
| --- | --- | --- |
| **Frontend (React + Vite)** | Azure Static Web Apps (Free) | https://red-island-02c3d7a00.6.azurestaticapps.net |
| **Backend (.NET 10 LTS API)** | Azure App Service Linux (Free F1, Central India) | https://nori-api-app-fecwgwghdcdzb9g5.centralindia-01.azurewebsites.net |
| **Health Check** | — | https://nori-api-app-fecwgwghdcdzb9g5.centralindia-01.azurewebsites.net/health |
| **Database (PostgreSQL)** | Neon (Free, Singapore pooler) | `neondb` (`20261229135652_InitialCreate` applied) |

> **Note:** Stage 1 (prompt → business questions → specification), project management (create, search, filter, delete), JWT auth, and Stage 3 (enterprise upgrade ZIP export) work on the live cloud deployment. **Stage 2's dynamic `vite preview` subprocess** requires local ports and is best demonstrated locally.

---

## Tech Stack

| Layer | Technology |
| --- | --- |
| **Frontend** | React 18, Vite 5, TypeScript, Tailwind CSS, Axios (90s timeout + `AbortController`), Monaco Editor, React Router 6 |
| **Backend** | ASP.NET Core **10 LTS** (`net10.0`) Web API (C#), Modular Monolith, Swagger/OpenAPI |
| **Database** | **PostgreSQL** via Entity Framework Core (`Npgsql.EntityFrameworkCore.PostgreSQL`), 9 tables + performance indexes |
| **Security** | JWT Bearer Auth + BCrypt password hashing, **`SuperAdmin` role with full access & user-deletion authority** (`SuperAdminOnly` / `AdminOrSuperAdmin` policies; adaptable per prompt in generated apps), path-traversal protection, fixed-window rate limiting (`120 req/min/IP`), `2 MB` request body limit, `CORS_ALLOWED_ORIGINS` env config |
| **AI Providers** | **Groq** (`openai/gpt-oss-120b` via `GROQ_API_KEY`, automatic retry fallback for JSON output) **or** **Google Gemini** (`gemini-3.5-flash-lite` via `GEMINI_API_KEY` + `x-goog-api-key` header) |
| **Testing** | xUnit (`tests/Nori.Api.Tests/`, **15 / 15 passing** on `net10.0`) |

---

## Database Schema (PostgreSQL)

Applied via EF Core migration `20261229135652_InitialCreate`:

- **`Users`** — Accounts, BCrypt `PasswordHash`, `Role` (`Unique(Email)`)
- **`Projects`** — Project metadata, `Status`, `LatestVersion`, `PreviewUrl` (indexes: `Status`, `CreatedAt`, `UserId`)
- **`Conversations`** — Prompt, clarification Q&A, follow-up history (index: `(ProjectId, CreatedAt)`)
- **`Specifications`** — Structured spec JSON & explicit `IsApproved` gate (index: `(ProjectId, IsApproved)`)
- **`GeneratedFiles`** — Versioned source files (`Unique(ProjectId, VersionNumber, FilePath)`)
- **`ProjectVersions`** — Version snapshots & summaries (index: `(ProjectId, VersionNumber)`)
- **`BuildHistories`** — Build logs, status, errors, execution mode (index: `(ProjectId, CreatedAt)`)
- **`UpgradeHistories`** — Stage 3 upgrade reports & ZIP path (index: `(ProjectId, CreatedAt)`)
- **`AuditLogs`** — Audit trail for auth, project create/delete, spec approve, enterprise upgrade (index: `(Action, CreatedAt)`)

*(No API keys or plain-text passwords are ever stored in the database.)*

---

## Performance & Quality Highlights

- **Backend:** `.AsNoTracking()` on all read-only queries, `.AsSplitQuery()` on `GetProject`, `Select()` projections, server-side pagination/search/status filtering/sorting on `GET /api/projects`, `IMemoryCache` (30s TTL) on `/api/system/status`, Brotli/Gzip response compression, `RequestTimingMiddleware` (`Server-Timing` header + slow-endpoint warning ≥ 500ms), `GlobalExceptionMiddleware`, and disk-streamed ZIP downloads via `PhysicalFile(...)`.
- **Frontend:** Route-level `React.lazy()` + `Suspense` (measured initial JS bundle cut from **291 KB → ~250 KB**), `ErrorBoundary`, `useDebounce`, `AbortController` cancellation, `React.memo(StatusBadge)`, `useMemo`, `401` token cleanup, and friendly user-facing error handling (`"Experienced high demand. Try again."`, `"Faced problem, try again."`).

---

## Prerequisites (Local Setup)

- **.NET 10 SDK** (or .NET 11 SDK; `global.json` uses `rollForward: latestMajor`)
- **Node.js 20+** and **npm**
- **PostgreSQL** (e.g., free [Neon](https://neon.tech) account)
- **Groq API Key** (`GROQ_API_KEY`) **or** **Google Gemini API Key** (`GEMINI_API_KEY`)
- **Docker** (optional — falls back to `LocalFallback` subprocess runner automatically)

---

## Environment Configuration

Never commit secrets to Git. Set them via environment variables or `.NET User Secrets`:

```powershell
# AI Provider (choose Groq OR Gemini)
$env:GROQ_API_KEY = "YOUR_GROQ_API_KEY"
$env:GROQ_MODEL = "openai/gpt-oss-120b"
# OR
$env:GEMINI_API_KEY = "YOUR_GEMINI_API_KEY"
$env:GEMINI_MODEL = "gemini-3.5-flash-lite"

# PostgreSQL (supports standard postgresql:// URI directly, e.g. from Neon)
$env:DATABASE_URL = "postgresql://user:password@host/neondb?sslmode=require"

# Security & CORS
$env:JWT_SECRET = "replace-with-32-plus-char-random-secret"
$env:CORS_ALLOWED_ORIGINS = "http://localhost:5173,https://red-island-02c3d7a00.6.azurestaticapps.net"
```

Apply EF Core migrations against PostgreSQL:
```powershell
dotnet tool install --global dotnet-ef
dotnet ef database update --project backend/Nori.Api
```

---

## Running & Testing Locally

### Terminal 1 — Backend API
```powershell
dotnet run --project backend/Nori.Api --urls http://localhost:5000
```
- Swagger UI: `http://localhost:5000/swagger`
- Health check: `http://localhost:5000/health`

### Terminal 2 — React Frontend
```powershell
cd frontend
npm install
npm run dev
```
- Nori UI: `http://localhost:5173`

### Automated Tests
```powershell
dotnet test Nori.sln
```
- Verified: **15 / 15 passed** on `net10.0`.

---

## Repository Layout

```text
d:\Nori\
├── .github/workflows/                       # Azure App Service & Static Web Apps CI/CD
├── global.json                              # .NET 10 SDK configuration
├── Nori.sln                                 # .NET solution
├── backend/Nori.Api/                        # ASP.NET Core 10 LTS Web API
│   ├── Domain/Entities.cs                   # All 9 EF Core entities
│   ├── Infrastructure/NoriDbContext.cs      # PostgreSQL DbContext & indexes
│   ├── Infrastructure/AiService.cs          # Generic AI service (Groq & Gemini)
│   ├── Infrastructure/AppExecutionService.cs # Isolated Vite build & preview runner
│   ├── Infrastructure/Middleware.cs         # GlobalException & RequestTiming middleware
│   ├── Infrastructure/PathSecurity.cs       # Path traversal & extension guard
│   ├── Migrations/                          # Real EF Core InitialCreate migration
│   ├── Application/Dtos.cs                  # Typed API DTOs
│   ├── Application/JwtTokenService.cs       # JWT signing
│   ├── Application/EnterpriseUpgradeService.cs # Stage 3 generator & ZIP packager
│   └── Controllers/                         # Auth, System, Workflow REST APIs
├── tests/Nori.Api.Tests/                    # xUnit unit & controller tests (15/15 passing)
├── frontend/                                # React + Vite + TS + Tailwind + Monaco UI
│   └── public/                              # nori-logo.svg, favicon.svg, staticwebapp.config.json
├── templates/react-vite-starter/            # Verified base template & cached node_modules
├── samples/
│   ├── employee-management/                 # Reference generated React app
│   └── employee-management-enterprise/      # Enterprise upgrade sample overview
└── docs/DEVELOPMENT_REPORT.md               # Strategy, Thought Process & Issues Encountered
```

For full architectural reasoning, trade-offs, and actual issues encountered during development, see [`docs/DEVELOPMENT_REPORT.md`](docs/DEVELOPMENT_REPORT.md).
