# Nori — Development Report

**Application:** Nori (AI-Powered Application Builder)  
**Repository:** https://github.com/abhijit737/Nori  
**Live Frontend:** https://red-island-02c3d7a00.6.azurestaticapps.net  
**Live Backend:** https://nori-api-app-fecwgwghdcdzb9g5.centralindia-01.azurewebsites.net  
**Database:** Neon PostgreSQL (`neondb`, Singapore pooler)  
**Date:** December 2026

---

## 1. Strategy

### Overall Approach and Architecture
Nori is implemented as a **Clean Architecture-inspired modular monolith** designed to take a plain-language business idea through three explicit, auditable stages while keeping deployment simple and cost at **\$0/month**:

- **Frontend (`frontend/`):** React 18 + Vite 5 + TypeScript + Tailwind CSS + Axios (`90s` timeout + `AbortController`) + React Router 6, hosted on **Azure Static Web Apps (Free)**.
  - Persistent sidebar listing all projects with status, full-card click-to-open navigation, inline rename (`PUT /api/projects/{id}`), and delete (`DELETE /api/projects/{id}`).
  - Business-friendly copy across Dashboard and Stage 1/2/3 screens—no raw JSON, source code, API endpoints, or technical jargon exposed to non-technical users.
  - Dismissible error/notice banners (`X` button) and friendly fallback messages (`"Experienced high demand. Try again."`, `"Faced problem, try again."`).
- **Backend (`backend/Nori.Api/`):** ASP.NET Core **10 LTS** (`net10.0`) Web API hosted on **Azure App Service Linux (Free F1, Central India)**, organized into `Domain/`, `Infrastructure/`, `Application/`, and `Controllers/`.
  - Middleware: `GlobalExceptionMiddleware` (never leaks internal stack traces; maps missing AI key to `503 AI_NOT_CONFIGURED` and client disconnects to `499`), `RequestTimingMiddleware` (`Server-Timing` header + slow-request warning ≥ 500 ms), Brotli/Gzip response compression, fixed-window rate limiting (`120 req/min/IP`), `2 MB` request body limit, and `CORS_ALLOWED_ORIGINS` env configuration.
- **Database (Neon PostgreSQL):** Entity Framework Core (`Npgsql.EntityFrameworkCore.PostgreSQL`), accepting standard `DATABASE_URL` (`postgresql://...`) URIs directly. Real migration `20261229135652_InitialCreate` applied with 9 tables (`Users`, `Projects`, `Conversations`, `Specifications`, `GeneratedFiles`, `ProjectVersions`, `BuildHistories`, `UpgradeHistories`, `AuditLogs`) and targeted performance indexes.
- **Security & Roles:** JWT Bearer authentication + BCrypt password hashing (`AuthController.cs`). The first registered user becomes **`SuperAdmin`** (full access + exclusive user-deletion authority via `GET/DELETE /api/users` with `USER_DELETED` audit logging). Authorization policies: `SuperAdminOnly` and `AdminOrSuperAdmin`.

### How Prompts Become a Spec, Code, and Live Preview
1. **Prompt → Specification (Stage 1):**
   - `POST /api/requirements/analyze` calls the provider-agnostic `IAiService` (`AiService.cs`) with strict instructions to ask **only business and workflow questions** (never asking about OAuth/JWT, tech stacks, frameworks, databases, or APIs).
   - Answers are entered via **multi-select suggestion chips** (or free text) and saved via `POST /api/requirements/clarify`.
   - `POST /api/specifications/generate` creates a structured spec requiring **`SuperAdmin`**, domain-appropriate roles, explicit **user-deletion authority**, and prompt-driven permission rules.
   - The UI renders a **clean human-readable summary** (Application Name, Description, Who Uses It, Screens, Key Features, Business Rules)—hiding raw JSON and filtering technical phrasing like `RBAC` from Key Features.
   - **Mandatory gate:** `POST /api/generation/{projectId}` refuses to run until `Specification.IsApproved == true`. Once confirmed, Nori automatically triggers generation once.
2. **Specification → Code (Stage 2):**
   - `AiService.GenerateAppFilesAsync` loads **`backend/Nori.Api/Infrastructure/GenerationRules.md`** (single source of truth) enforcing mandatory form validations (no future DOBs, valid email/phone, required fields, non-negative numbers, duplicate checks, inline errors), null-safety (`?.`), full interactive CRUD, demo login credentials + Register tab + Show/Hide password toggles, domain reasoning, and distinct Lucide icons.
   - `PathSecurity` blocks traversal (`..`), Windows drive letters, `node_modules`, and disallowed extensions.
   - `ParseFilesEnvelope` safely handles array, object-map, and double-encoded JSON responses; `UnescapeIfDoubleEncoded` cleans literal `\n`, `\"`, and `` \` `` tokens before saving to PostgreSQL (`GeneratedFiles`, `ProjectVersions`, `BuildHistories`).
3. **Code → Run and Live Preview:**
   - **Local mode:** `AppExecutionService` copies `templates/react-vite-starter`, links cached `node_modules` via directory junction/symlink, runs `vite build` (60s timeout), and launches an isolated `vite preview` subprocess.
   - **Cloud mode (Azure Free F1):** When `npm`/`vite` subprocesses are unavailable, the backend gracefully saves all generated source files (`BuildStatus: "Skipped"`) and returns `200 OK`.
   - **In-browser live UI preview (`frontend/src/utils/buildPreviewHtml.ts`):** Renders the generated React/JSX app directly inside a full-width sandboxed `<iframe>` (`srcDoc`) using React 18 UMD, Tailwind CDN, and Babel Standalone—no code exposed, no dynamic server port needed. Includes:
     - Safe in-memory `localStorage` shim so CRUD works without `SecurityError` inside the sandbox.
     - Automatic `Show/Hide` toggle injected onto every `<input type="password">`.
     - Real 30+ icon Lucide SVG path lookup (distinct icons for Dashboard, Patients, Calendar, Stethoscope, Pill, Edit, Trash, Search, Settings, LogOut, etc.).
     - TypeScript `normalizeSource()` unescaping double-encoded strings and escaped backticks before `JSON.stringify`.
     - Synchronous `ReactDOM.createRoot` wrapper detecting React 18 async self-mounting.
     - **Per-project self-healing auto-repair:** Preview errors post `NORI_PREVIEW_ERROR` to the parent window, triggering an automatic `POST /api/projects/{id}/follow-up` repair for **that project only** (capped at 2 attempts per version to prevent loops).

### Models, Frameworks, and Infrastructure Chosen — and Why
| Choice | Why Chosen |
| --- | --- |
| **ASP.NET Core 10 LTS (`net10.0`)** | Native Azure App Service Linux runtime; strong typing, DI, middleware pipeline, and fast performance. (Upgraded from .NET 8 to match Azure Portal's `.NET 10 (LTS)` option.) |
| **React 18 + Vite 5 + TypeScript + Tailwind** | Fast builds, strict API typing, easy lazy-loading code splitting (`React.lazy` + `Suspense`), clean dark UI, and strong ecosystem/SEO support compared to Rust-based WebAssembly frontends. |
| **Neon PostgreSQL (Free tier)** | \$0/month forever serverless Postgres in Singapore—avoided Azure Postgres B1ms (~USD 12–16/mo after free tier, and ~USD 610/mo default Production preset!). PostgreSQL was also chosen with **future RAG / VectorDB (`pgvector`)** support in mind. |
| **Groq (`openai/gpt-oss-120b`) behind generic `IAiService`** | First tried **Google Gemini API**, but hit model unavailability/retirements (`2.0-flash`, `2.5-flash`) and `503 high demand` (`3.5-flash-lite`). Switched to **Groq LLM API** for fast, free-tier inference with decent output. `AiService` keeps the architecture provider-agnostic so it can be **switched to Claude (Anthropic)** or another provider if needed. |
| **Azure App Service Free F1 + Azure Static Web Apps Free + GitHub Actions** | Hosted on **Azure** at \$0/month with automated **CI/CD pipelines handled through GitHub Actions** directly from `abhijit737/Nori`. |

### How the Prototype Path and Enterprise Path Differ — and What They Share
- **Shared:** Confirmed Stage 1 specification, roles (`SuperAdmin` + domain roles), prompt-driven business rules, generated React frontend files, `PathSecurity` checks, and `AuditLogs` tracking.
- **Prototype Path (Stage 2):** Focuses on speed and zero-setup interactivity. Persists app data in `localStorage` (with in-memory iframe fallback) and renders immediately inside the browser sandbox for live CRUD testing and follow-up edits.
- **Enterprise Path (Stage 3 — `EnterpriseUpgradeService.cs`):** Distinct workflow (`POST /api/projects/{id}/enterprise-upgrade`) displaying all 8 minimum standards and generating a separate repository ZIP containing:
  - `frontend/` (template skeleton + generated app + `frontend/Dockerfile`)
  - `backend/` (ASP.NET Core Web API, `Npgsql` PostgreSQL `AppDbContext`, JWT Bearer auth, `SuperAdminOnly` & `AdminOnly` policies, `AuditLog`, JSON logging, centralized error handler with `traceId`, `backend/Dockerfile`)
  - `tests/Enterprise.Tests.csproj` + `tests/HealthTests.cs` (runnable xUnit project)
  - `.github/workflows/ci.yml` (`dotnet build`, `dotnet test`, frontend build, `npm audit`)
  - `docs/openapi.yaml`, `docs/ENTERPRISE_UPGRADE_REPORT.json` (secret regex scan + input validation review + honest disclaimer), `docker-compose.yml`, `.env.example`, and `README.md`.
  - Streamed from disk via `PhysicalFile(...)` instead of buffering the entire ZIP in RAM.

### What Was Built vs. Reused
- **Reused:** ASP.NET Core 10, EF Core + Npgsql, Swagger, BCrypt, JWT Bearer, xUnit, Vite + React + Tailwind, Babel Standalone (in-browser JSX), Groq & Gemini REST APIs, GitHub Actions, Azure Static Web Apps/App Service, Neon PostgreSQL.
- **Built:** Stage 1 business-only analysis & approval gate, single-source `GenerationRules.md`, provider-agnostic `AiService` (Groq + Gemini + JSON retry + unescaping), `AppExecutionService`, `buildPreviewHtml.ts` (in-browser bundler, `localStorage` shim, password toggle enhancer, Lucide SVG map, self-healing auto-repair loop), `PathSecurity`, `GlobalExceptionMiddleware`, `RequestTimingMiddleware`, `SuperAdmin` user-deletion endpoints, sidebar project management (open/rename/delete), and Stage 3 enterprise packager & secret scanner.

---

## 2. Thought Process

### Main Decisions, Alternatives Considered, and Reasons
- **In-browser iframe preview (`srcDoc`) vs. server-hosted dynamic Vite ports:** Originally built isolated `vite preview` subprocesses (`AppExecutionService`). That worked locally, **but** failed on Azure Free F1 (no dynamic ports, low RAM). Adding `buildPreviewHtml.ts` made Stage 2 genuinely live on free cloud hosting—while retaining `AppExecutionService` for local Vite builds.
- **Modular monolith vs. microservices:** Chose a single ASP.NET Core Web API solution (`Nori.Api` + `Nori.Api.Tests`) to minimize glue overhead and keep CI/CD simple.
- **Single-source `GenerationRules.md` vs. scattering rules across code:** Keeping validation, auth, null-safety, CRUD, and icon rules in one markdown file loaded into `AiService` means changing any rule requires editing exactly one file—not hunting through multiple prompt strings.
- **React vs. Rust (WebAssembly) for the frontend:** Considered using Rust for the frontend, **but** Rust/WASM frontends have weaker SEO characteristics and a smaller UI ecosystem/tooling footprint, so **React** was chosen instead.
- **PostgreSQL on Neon (with future RAG / VectorDB in mind):** Chose **PostgreSQL** so the same database can support future **RAG and vector storage** (e.g., `pgvector`) without adding a separate database, and hosted it on **Neon** for cost efficiency (\$0/month free tier).
- **Provider-agnostic `AiService` (Gemini → Groq → swappable to Claude):** Initially integrated Google Gemini API, faced availability/retirement issues, and moved to **Groq** with decent output quality. The `IAiService` abstraction allows **switching to Claude** or any other LLM provider later if needed.
- **Azure hosting + GitHub Actions CI/CD:** Hosted both frontend and backend on **Azure** free tiers with automated builds, tests, and deployments handled through **GitHub Actions**.
- **Hide raw JSON/code in the main UI vs. developer-first split-screen:** Initially built a split-screen Monaco code editor + preview. Real user testing showed non-technical users preferred seeing **only the business summary and the live working UI**—and removing the eager Monaco import also shrank `ProjectWorkspacePage` from `39.88 KB → 28.30 KB` (−29% before later feature additions).
- **Neon PostgreSQL vs. Azure Database for PostgreSQL:** Azure's default `Production` preset showed ~USD 610/month (even B1ms becomes ~USD 12–16/month after 12 months). Switched to Neon free tier (\$0/month forever) with zero code friction.

### Trade-offs Accepted
- **Speed & \$0 cost vs. full container isolation:** Local subprocesses and sandboxed `srcDoc` iframes are great for single-user demos and free hosting, **not** hardened multi-tenant execution (which requires Docker/Firecracker micro-VMs).
- **Capability vs. guardrails:** Restricting generated apps to `react`, `react-dom`, `lucide-react`, and `tailwindcss` prevents arbitrary package hallucination and speeds up builds, at the cost of not supporting every third-party chart/UI library.
- **LLM reliability vs. strict schema enforcement:** Retrying Groq without `response_format: json_object` and applying safe JSON extraction/unescaping improved success rates significantly, though it required careful defensive parsing.
- **Self-healing retries vs. latency/cost:** Capped automatic preview error repair at **2 attempts per version** to avoid runaway API calls or infinite repair loops.

### What Was Deliberately Left Out — and Why
- Visual drag-and-drop canvas editor, multiplayer collaboration, custom domain publishing, billing, and multi-tenant hosting (explicitly out of scope).
- Automated cloud provisioning (AWS/Azure cluster creation)—Nori exports `Dockerfile`s and `docker-compose.yml` for customer-owned infrastructure.
- Generating full entity-specific EF Core migrations/controllers inside Stage 3 automatically (would multiply failure modes; clearly flagged as scaffolded requiring engineering review).

### What Would Change With More Time
- Generate complete entity-specific PostgreSQL migrations, CRUD controllers, and React API integration directly inside Stage 3.
- Migrate Nori's JWT storage from `localStorage` to `HttpOnly; Secure; SameSite=Strict` cookies and add refresh tokens.
- Run generated prototypes inside ephemeral Docker/Firecracker sandboxes with CPU/memory caps.
- Add `WebApplicationFactory` integration tests + Testcontainers (Postgres) + Vitest/Playwright frontend E2E tests.
- Add SSE streaming so users see live progress while apps generate.
- Add per-user rate limiting specifically on AI-calling endpoints.

---

## 3. Issues Encountered (Actual)

| # | Problem | Diagnosis | Resolution / Workaround |
| --- | --- | --- | --- |
| 1 | **Docker & PostgreSQL unavailable locally** | `docker --version` and `psql --version` returned not found during initial setup. | Built `LocalFallback` execution adapter, kept real `Npgsql` provider, and later provisioned live **Neon PostgreSQL** + applied `20261229135652_InitialCreate`. |
| 2 | **Azure Postgres default cost (~USD 610/mo)** | Screenshot caught `Production` + High Availability selected (`D4ads_v5`). | Switched to **Neon PostgreSQL** free tier (\$0 forever) and added `DATABASE_URL` URI normalization in `Program.cs`. |
| 3 | **Azure App Service `.NET 10` only / role-assignment error** | Azure dropdown offered `.NET 10 (LTS)`; Deployment Center failed with `"The role assignment already exists"`. | Upgraded `global.json`, `Nori.Api.csproj`, and `Nori.Api.Tests.csproj` to **`net10.0`** (15/15 tests pass). Resolved Deployment Center via `SCM Basic Auth` + `Basic authentication`. |
| 4 | **Azure backend returned `404` on `/health`** | Root URL served `"Microsoft Azure App Service - Welcome"` even after green GitHub Actions deploy. | Set explicit **Startup Command**: `dotnet Nori.Api.dll` under Configuration and updated workflow to publish `backend/Nori.Api/Nori.Api.csproj` specifically (not `Nori.sln`). |
| 5 | **CORS preflight blocked live frontend** | OPTIONS check returned `204` with empty `Access-Control-Allow-Origin` for `https://red-island-02c3d7a00.6.azurestaticapps.net`. | Added env-driven `CORS_ALLOWED_ORIGINS` in `Program.cs` and set it in Azure App Service Environment Variables. |
| 6 | **React Error `#310` crashing workspace** | `useMemo` was placed *after* early `if (loading) return` / `if (!project) return` returns in `ProjectWorkspacePage.tsx`. | Moved all hooks above early returns; verified clean production build. |
| 7 | **Gemini model retirements & `503` high demand** | `gemini-2.0-flash` → `404`; `gemini-2.5-flash` → `404` ("no longer available to new users"); `gemini-3.5-flash-lite` → `503 high demand` & `30s` Axios timeout. | Switched to `x-goog-api-key` header, surfaced sanitized `error.message`, raised Axios timeout to `90s`, added friendly `"Experienced high demand. Try again."`, and refactored into provider-agnostic **`AiService`** supporting **Groq (`openai/gpt-oss-120b`)**. |
| 8 | **Groq `400 Failed to generate JSON` & double-encoded JSX** | Strict `json_object` mode failed on large multi-file outputs; LLM returned double-encoded strings (`\"`, `\n`) and escaped backticks (`` \` ``), causing Babel `\uXXXX` syntax errors. | Added `max_completion_tokens: 16384`, fallback retry without `response_format`, multi-format `ParseFilesEnvelope`, and `normalizeSource()` in TypeScript (fixed a subtle bug where escaping inside a JS template literal broke regexes) + `UnescapeIfDoubleEncoded()` in `AiService.cs`. |
| 9 | **`POST /api/generation`, `/build`, `/follow-up` returned `500` on Azure** | `AppExecutionService.WriteAndBuildAsync` attempted to spawn `npm`/`vite` inside Azure Free F1 Linux container. | Wrapped runner calls in graceful `try/catch` saving generated files directly to Neon PostgreSQL (`BuildStatus: "Skipped"`) and rendering live via `buildPreviewHtml.ts`. |
| 10 | **Giant `+` icon, `SecurityError` on `localStorage`, and React 18 false export error** | Generic `IconStub` omitted `width`/`height`; sandboxed iframe blocked `localStorage`; React 18 async `createRoot().render()` meant `rootEl.hasChildNodes()` was still `false` synchronously, showing a false error below the working login screen. | Added explicit SVG `width`/`height` + 30+ real Lucide icon paths; added safe in-memory `localStorage` shim; wrapped `ReactDOM.createRoot` to detect async self-mounting synchronously. |
| 11 | **Missing validation in generated app (`DOB: 2026-12-31`, `Contact: "test"`) & `form is not defined`** | LLM skipped input validation and occasionally emitted undeclared variables or missing null checks. | Created single-source **`GenerationRules.md`** (future DOB block, email/phone regex, required/duplicate checks, null safety, demo credentials + Register tab, password toggle) and added **per-project self-healing auto-repair** (`NORI_PREVIEW_ERROR`, max 2 retries). |
| 12 | **TypeScript `TS2339` on `import.meta.env`** | Missing Vite client type declaration in manual scaffold. | Added `frontend/src/vite-env.d.ts`. |
| 13 | **Stage 3 export missing `frontend/Dockerfile` & `tests/*.csproj`** | Audit against task brief caught `docker-compose.yml` referencing a missing `frontend/Dockerfile` and `HealthTests.cs` lacking a `.csproj`. | Updated `EnterpriseUpgradeService.cs` to emit both files, copy template skeleton into `frontend/`, run `dotnet test` in CI, add Input Validation report item, and added `EnterpriseUpgradeServiceTests`. |

### Measured Results
- **Backend automated tests:** `dotnet test Nori.sln` → **15 / 15 passed** on `net10.0`.
- **Frontend initial JS bundle optimization:** `291,473` B → `250–254 KB` (route-level `React.lazy()` + `Suspense`, `ProjectWorkspacePage` split out as lazy chunk, and removing eager Monaco dropped that chunk from `39.88 KB → 28.30 KB` before later UI additions).
- **Live end-to-end verified:** User auth (JWT + BCrypt), Neon PostgreSQL persistence, project create/rename/delete, Stage 1 business-only clarifying questions (Groq `openai/gpt-oss-120b`), readable spec summary, Stage 2 live in-browser Clinic Management UI (`v1` → `v4`, theme follow-up edit, CRUD table, search, icons), and Stage 3 enterprise upgrade ZIP generation.

### Problems Still Open at Submission — and Their Impact
- **API keys shared during debugging must be rotated:** Rotate any Gemini/Groq API keys pasted in screenshots/chat in their respective consoles and update Azure Environment Variables.
- **Stage 3 scaffold depth:** Entity-specific EF Core migrations, CRUD controllers, and full domain validation rules still require human engineering review before live production launch.
- **In-browser preview limits vs. full Vite build:** Complex apps using packages outside `react`, `react-dom`, `lucide-react`, and `tailwindcss` require running locally with Node/npm.
- **Free-tier cold starts:** Azure App Service Free F1 sleeps when idle, causing occasional slower first responses.
- **Frontend automated tests & HttpOnly cookies:** Backend has 15 xUnit tests; frontend Vitest/Playwright tests and cookie-based JWT storage remain future work.

### Where the Tool Fails Today (Known Limits)
- **Best suited for:** CRUD dashboards, trackers, clinics/HR/inventory tools, portals, and internal business apps (~3–10 focused files).
- **Handles poorly:** Real-time multiplayer apps, 3D/canvas editors, video/audio tools, payment gateway integrations, native mobile apps, and large microservice systems.
- **Size/complexity limit:** Sending full file context on follow-up prompts works reliably for small-to-medium apps (~3–10 files); past ~20 large files, context limits, JSON truncation, and hallucinated edits increase.

### Lessons That Would Change the Approach Next Time
- **Inspect host constraints and API model lifecycles first:** Testing Azure Free F1 limits, cost defaults, and active model IDs early avoids wasted deployment cycles.
- **Build provider-agnostic AI abstractions from day one:** Free-tier LLM APIs frequently deprecate models or rate-limit unexpectedly; swapping providers cleanly via env vars saved the demo.
- **Never trust raw LLM JSON/JSX formatting:** Always combine defensive multi-format parsing, double-escape normalization, single-source generation rules, and bounded self-healing repair loops.
- **Design for non-technical users early:** Testing with real prompts exposed jargon (`RBAC`, raw JSON, technical auth questions, missing demo login credentials, invalid future DOBs) that automated unit tests never caught.

**Note - Due to Time Constraint the Premium Feature Remained to Test**
