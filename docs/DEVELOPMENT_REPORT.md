# Nori — Development Report

**Application:** Nori (AI-Powered Application Builder)  
**Date:** December 2026

---

## 1. Strategy

### Overall Architecture
Nori is implemented as a **Clean Architecture-inspired modular monolith** to maximize clarity and delivery speed within a short timeline:

- **Frontend (`frontend/`):** React 18 + Vite + TypeScript + Tailwind CSS + Axios + Monaco Editor + React Router. Features a dark developer-tool shell with custom Nori logo and favicon, project dashboard, JWT auth page, and a tabbed 3-stage workspace (`Prompt & Clarify`, `Specification`, `Code & Live Preview`, `Enterprise Upgrade`, `History`).
- **Backend (`backend/Nori.Api/`):** ASP.NET Core 8 Web API organized into `Domain/`, `Infrastructure/`, `Application/`, and `Controllers/`. Exposes REST APIs documented with Swagger UI (`/swagger`).
- **Database:** Entity Framework Core configured for **PostgreSQL** (`Npgsql.EntityFrameworkCore.PostgreSQL`), storing `User`, `Project`, `Conversation`, `Specification`, `GeneratedFile`, `BuildHistory`, `ProjectVersion`, `UpgradeHistory`, and `AuditLog`. For developer machines without a local Postgres instance, `Database:UseInMemoryFallback=true` provides an explicit non-persistent fallback with a loud startup warning.
- **Security:** JWT Bearer authentication (`JwtBearer`) with BCrypt password hashing (`BCrypt.Net-Next`). API keys are read strictly from environment variables or .NET User Secrets and never sent to the frontend.

### Prompt → Specification → Code → Live Preview
1. **Stage 1 (Requirement Understanding):** `POST /api/requirements/analyze` sends the plain-English prompt to Google Gemini requesting structured JSON (`summary`, `ambiguities`, `questions`). Answers are saved via `POST /api/requirements/clarify`, and `POST /api/specifications/generate` produces a structured editable JSON specification. `POST /api/generation/{projectId}` refuses to run until `Specification.IsApproved == true`.
2. **Stage 2 (Code Generation & Execution):** `GeminiAiService.GenerateAppFilesAsync` generates React + JSX source files constrained to the pre-installed starter packages (`react`, `react-dom`, `lucide-react`, `tailwindcss`). `PathSecurity` rejects unsafe paths, traversal (`..`), and disallowed extensions before writing to `generated/<projectId>/`. `AppExecutionService` reuses the pre-cached `templates/react-vite-starter/node_modules` (via junction on Windows / symlink on Unix), runs `npx vite build` in an isolated subprocess with a 60s timeout, spawns `npx vite preview` on a free local port, and surfaces the live URL inside an iframe. On build failure, Nori performs **one controlled repair attempt** via Gemini. Follow-up prompts send only the existing files + requested delta and restore the previous working version if the modified build fails.
3. **Stage 3 (Enterprise Upgrade):** A distinct endpoint (`POST /api/projects/{id}/enterprise-upgrade`) creates a separate repository structure (`frontend/`, `backend/`, `tests/`, `.github/workflows/ci.yml`, `docs/openapi.yaml`, `docker-compose.yml`, `.env.example`, and `docs/ENTERPRISE_UPGRADE_REPORT.json`), scans prototype files for hardcoded secret patterns, explicitly flags items that are *scaffolded* versus *implemented* and require human review, and packages everything as a downloadable ZIP.

### What Was Built vs. Reused
- **Reused:** ASP.NET Core 8, EF Core + Npgsql, Swagger, Monaco Editor, Vite + React + Tailwind template, Google Gemini REST API (`generateContent`), `lucide-react`.
- **Built:** Stage 1 clarification & approval gate, Gemini JSON prompt orchestration, safe file merging & path-traversal defense, isolated subprocess build/preview lifecycle manager, version rollback on failed follow-up build, Stage 3 enterprise packager & secret scanner, custom Nori UI & branding.

---

## 2. Thought Process

### Key Decisions & Alternatives Considered
- **Target .NET 8 LTS over .NET 11:** The machine has both `.NET 8.0.101` and `.NET 11.0.101` installed. Pinning `global.json` to `8.0.101` (`rollForward: latestFeature`) ensured immediate compatibility with mature `Npgsql.EntityFrameworkCore.PostgreSQL 8.0.11`, `JwtBearer 8.0.11`, and Swashbuckle packages.
- **Modular Monolith over Microservices:** Microservices add deployment overhead, network serialization, and debugging friction without helping a time-boxed builder deliver end-to-end value.
- **Predefined Vite Starter Template vs. Generating Everything:** Letting an LLM generate `package.json`, `vite.config.js`, and Tailwind configs introduces frequent version mismatches and slow repeated `npm install` runs. Providing a verified skeleton + cached `node_modules` keeps builds fast and deterministic.
- **Strict Honesty Over Fake AI Mode:** When `GEMINI_API_KEY` is absent, Nori returns `503 AI_NOT_CONFIGURED` and surfaces a clear setup banner rather than returning hardcoded fake AI responses.

### Trade-offs Accepted
- **Speed vs. Isolation:** Because Docker is not installed on the development machine, the working runner uses local isolated subprocesses (`LocalFallback`) instead of Docker containers. This is fast and zero-setup for demos, but **not safe for multi-tenant untrusted users** in production.
- **Prototype Simplicity vs. Backend Coupling:** Generated Stage 2 prototypes persist data in `localStorage` so they build and preview cleanly with zero database provisioning. The Stage 3 upgrade introduces the separated ASP.NET Core + PostgreSQL architecture.
- **Template Constraints vs. Package Freedom:** Restricting generated apps to `react`, `lucide-react`, and `tailwindcss` prevents arbitrary dependency installation and drastically improves first-try build rates, at the cost of not supporting every npm library automatically.

### Deliberately Left Out
- Visual drag-and-drop canvas editor, multiplayer collaboration, custom domain publishing, billing, and multi-tenant cloud sandboxing (all out of scope).
- Automatic AWS/GCP provisioning (Nori generates `Dockerfile` and `docker-compose.yml` for customer-owned infrastructure).

### What Would Change With More Time
- Implement true Docker/Firecracker container execution per generated project with CPU/memory caps and egress firewalling.
- Generate entity-specific EF Core models, controllers, migrations, and React API integration automatically inside Stage 3 instead of starter scaffolding.
- Add real integration tests (`WebApplicationFactory` + Testcontainers Postgres) and Playwright E2E tests for Nori itself.
- Stream Gemini tokens and Vite build logs in real time over Server-Sent Events (SSE).

---

## 3. Issues Encountered (Actual)

| Issue | Diagnosis | Resolution |
| --- | --- | --- |
| **Docker not installed on host** | `docker --version` failed during environment inspection. | Implemented `IAppExecutionService` with automatic Docker detection and a working `LocalFallback` subprocess adapter using dynamic ports and timeouts. Clearly surfaced `ExecutionMode` in `/api/system/status` and UI sidebar. |
| **PostgreSQL (`psql`) not installed locally** | `psql --version` returned not found and no Windows Postgres service existed. | Kept real `Npgsql.EntityFrameworkCore.PostgreSQL` as the default provider in `appsettings.json` and documented `dotnet ef` migration commands; added an explicit opt-in `Database:UseInMemoryFallback=true` setting in `appsettings.Development.json` with a loud startup warning so the API runs locally for testing. |
| **`GEMINI_API_KEY` not present in environment** | Checked env vars at startup (`NOT SET`). | Built a strict configuration check throwing `AiNotConfiguredException` → HTTP `503` with exact setup instructions, plus a visible warning banner in the UI. Live AI calls are intentionally not mocked. |
| **TypeScript `TS2339: Property 'env' does not exist on type 'ImportMeta'`** | First `tsc --noEmit` run on `frontend/` failed because `vite-env.d.ts` was missing from our manual scaffold. | Added `frontend/src/vite-env.d.ts` with `/// <reference types="vite/client" />` and re-ran TypeScript check + Vite production build. |
| **Slow repeated `npm install` risk for generated apps** | Installing packages per generated project takes ~60s+ and slows follow-up demos. | Pre-installed dependencies once in `templates/react-vite-starter/` and linked `node_modules` into generated project folders via Windows directory junction (`mklink /J`) / Unix symlink. |

### Open Problems & Current Limitations
- **Live Gemini end-to-end run pending user API key:** Without `GEMINI_API_KEY`, Stages 1 and 2 AI generation cannot be exercised against the live Gemini API in this environment; configuration, error handling, and build plumbing are in place.
- **No live PostgreSQL migration applied locally:** EF Core + Npgsql wiring is complete, but generating/applying the initial migration against a live Postgres server requires installing Postgres or pointing `ConnectionStrings:DefaultConnection` at a hosted instance (e.g., Neon or Docker Postgres).
- **LocalFallback security boundary:** Subprocess execution is intended strictly for single-user local evaluation, not public multi-tenant traffic.
- **Stage 3 scaffold depth:** Enterprise backend controllers/migrations for arbitrary AI-generated domain entities still require engineering review and completion before production deployment.
- **NPM audit warnings:** `npm install` reported dependency audit advisories in transitive tooling packages (to be triaged via Dependabot/upgrade pass in a hardened release).

### Where the Tool Fails Today & Known Limits on Size/Complexity
- **Non-CRUD / specialized apps:** Nori handles dashboards, trackers, portals, and internal CRUD apps well. It handles real-time multiplayer apps, 3D/canvas editors, video/audio processing, complex multi-step payment flows, or microservice architectures poorly.
- **Package ecosystem limits:** Generated Stage 2 prototypes are restricted to `react`, `react-dom`, `lucide-react`, and `tailwindcss`. Prompts requiring charting libraries, drag-and-drop kits, or custom native dependencies will either fall back to simpler UI or fail to build.
- **Single-file/context window limits:** Sending full existing source files into Gemini on every follow-up prompt works cleanly for small-to-medium apps (~5–15 files). Beyond ~20–30 large files, context size, latency, and hallucinated partial edits increase sharply.
- **Free cloud preview limitation:** Deploying Nori's backend on sleeping/restricted free PaaS containers does not support dynamic local ports for Stage 2 `vite preview` subprocesses; full Stage 2 live previews require local execution or an always-on VM/Docker host.

### Post-MVP Optimization & Test Verification
- Added `GlobalExceptionMiddleware`, `RequestTimingMiddleware` (`Server-Timing` header + slow-request warning > 500ms), `IMemoryCache` for `/api/system/status`, Brotli/Gzip response compression, fixed-window rate limiting (`120 req/min/IP`), and `2 MB` request body limit.
- Added EF Core indexes on `Project`, `Conversation`, `Specification`, `BuildHistory`, `ProjectVersion`, `UpgradeHistory`, and `AuditLog`; added `AsNoTracking()`, `AsSplitQuery()` on `GetProject`, `Select()` projections, pagination/filtering/sorting on `GET /api/projects`, and streamed ZIP downloads via `PhysicalFile(...)`.
- Added route-level `React.lazy()` + `Suspense`, `ErrorBoundary`, `useDebounce`, `AbortController` request cancellation, `React.memo(StatusBadge)`, and `useMemo`.
- **Measured frontend initial JS bundle reduction:** `291,473` bytes → `252,143` bytes (**−39,330 bytes / −13.5%**) on initial load, with `ProjectWorkspacePage` (39,020 B), `AuthPage` (2,854 B), and `CreateProjectPage` (2,595 B) split into lazy chunks.
- **Automated backend tests:** `tests/Nori.Api.Tests/` (xUnit) passing all tests covering `PathSecurity`, `JwtTokenService`, `GlobalExceptionMiddleware`, `WorkflowController.ListProjects`, and `EnterpriseUpgradeService` export completeness.

### Lessons Learned
- Inspecting the host environment first saved significant wasted effort around Docker and Postgres assumptions and let us design honest, explicit fallbacks.
- Starting with a pre-verified React/Vite template and strict path-security validation makes generated builds far faster and safer than asking an LLM to emit entire project configs.
