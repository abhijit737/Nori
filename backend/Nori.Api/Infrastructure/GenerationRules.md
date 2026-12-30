# Nori Generation & Validation Rules (Single Source of Truth)

Every application generated or updated by Nori MUST follow ALL rules below unless the user explicitly asks to override one.

## 1. Mandatory Form & Input Validations
- **Required fields:** Never accept empty or whitespace-only values for required fields (Name, Title, Email, Phone, Date, etc.). Trim inputs before saving.
- **Date of Birth (DOB):** MUST NOT be a future date. Enforce `max={new Date().toISOString().split('T')[0]}` on `<input type="date">` AND validate in JS before saving (`dob <= today`). Also reject impossible/ancient dates before `1900-01-01`.
- **Appointment / Booking / Event dates:** Validate against sensible rules (e.g., disallow past dates for new bookings unless editing historical records).
- **Email fields:** Must match a valid email pattern (`/^[^\s@]+@[^\s@]+\.[^\s@]+$/`).
- **Phone / Contact fields:** Must be either a valid email OR a valid phone number (7–15 digits, allowing spaces, `+`, `-`, `()`). Reject plain text like `"test"`.
- **Names & Text:** Reject strings with only numbers or symbols for person/entity names. Apply sensible min/max lengths.
- **Numbers / Amounts / Quantities:** Enforce numeric type, `min`/`max`, and prevent negative values for prices, ages, stock counts, and salaries.
- **Duplicates:** Warn or prevent duplicate unique values (e.g., duplicate email/ID) when adding a new record.
- **Inline error feedback:** Show clear, friendly inline validation error messages directly under/near the invalid field and **block form submission** until all rules pass. Never silently accept invalid data.

## 2. Full Interactive CRUD & Navigation
- Every primary entity MUST support **Add (form/modal), View (list/table), Edit, Delete (with confirmation), and Search/Filter**.
- Wire ALL sidebar/tab navigation buttons to working views — no dead buttons or placeholder screens.
- Seed 3–5 realistic sample rows with **valid** data (no future DOBs, valid emails/phones).
- Persist data safely using `localStorage` wrapped in `try/catch`.

## 3. Roles, Security & Business Rules
- Support **email + password login** with a **show/hide password toggle button** on all password fields, and role-based access (JWT-based auth in the Stage 3 enterprise backend; interactive demo login screen in Stage 2 prototypes when accounts are needed).
- When a Stage 2 prototype includes a login screen, **always display the seeded demo account credentials clearly below the Login button** (with one-click fill buttons for `SuperAdmin` and other roles) AND include a working **Register / Sign Up** tab so users are never locked out with `Invalid credentials`.
- Include `SuperAdmin` with full access plus domain-appropriate roles.
- State explicitly who has authority to delete users (default: `SuperAdmin` only, unless overridden by user prompt).
- Adapt role permissions dynamically to the user's prompt.
- Never hardcode real API keys, passwords, or secrets.

## 4. Clarifying Questions & User Experience
- Ask **only** business, workflow, and product questions — never technical stack/database/auth-protocol questions.
- Do not expose raw JSON, API endpoints, or source code to non-technical users in the main UI.

## 5. Domain Reasoning, Right Icons & Clean Output
- **Think through the domain first:** Before writing code, derive realistic fields, statuses, workflows, and edge-case validations specific to the user's industry (e.g., clinics: patients/doctors/appointments/prescriptions/working hours; HR: departments/leave approvals; inventory: SKU/quantity/reorder alerts).
- **Use the right icon for every module and action:** Always match each menu item and button with a distinct, appropriate `lucide-react` icon (e.g., `LayoutDashboard`, `Users`, `Calendar`, `Stethoscope`, `Pill`, `FileText`, `Plus`, `Pencil`, `Trash2`, `Search`, `Settings`, `LogOut`, `Eye`, `EyeOff`). Never reuse the same icon for unrelated actions.
- **Double-check variable & import integrity:** Never reference an undeclared variable (such as `form` or `editing`) or missing import. Verify every `onClick`/`onChange` handler matches an existing state/function.
- Generate 3–5 clean, focused JSX files (`index.html`, `src/App.jsx`, `src/components/...`, `src/pages/...`).
- Use only `react`, `react-dom`, `lucide-react`, and `tailwindcss`.
- Default-export `App` from `src/App.jsx`.
- Always guard nullable state/records with optional chaining (`record?.name`) or default values (`const form = editing ?? emptyForm`) so forms and modals never crash with `Cannot read properties of null`.
- Do NOT use external image URLs.
- Do NOT double-escape quotes, newlines, or backticks in source code.
