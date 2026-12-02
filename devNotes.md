# CCS – Development Notes

> Format: [GitHub Spec Kit](https://github.com/github/spec-kit) (constitution → spec → plan → tasks), kept in one file.
> **Every change to the repo adds an entry to the [Changelog](#8-changelog) and updates the affected sections.**

| | |
|---|---|
| Feature | `001-project-lifecycle` |
| Status | v0.1 – engine + web (project management) implemented and green in CI. Front-end roles split on 2026-12-02 (D-9): web = project management + AI + PDF review, desktop = 3D model work. Desktop is being reworked into CCS Model |
| Owner | Custom Connection Studio |
| Source process | `process/project_lifecycle_process.json` (diagrams in `docs/project_lifecycle.md`) |

---

## 1. Constitution

Non-negotiable principles. A change that breaks one needs an explicit amendment here first.

1. **One engine, many front-ends.** All workflow rules, validation, storage and diagrams live in the Rust engine (`engine/ccs-engine`). The web app and the WPF app call the same dispatcher (`Service::call`). Front-ends hold no business rules.
2. **Each front-end owns its job – no duplicate apps.** The **web app** is where projects are managed: the life-cycle steps, AI (Copilot) and PDF review/markup. The **desktop app (CCS Model, WPF)** is where 3D models are worked on (STEP via SolidCraft). A feature is built in one of them only. The two are **linked**: they share the same phase data on the share, and each opens the other at the same phase (FR-015).
3. **The process is data.** The flow lives in `process/project_lifecycle_process.json`, step forms live in `process/step_forms.json`, and the folder tree lives in `process/folder_layout.json`. Docs are generated from the process data and never edited by hand (`ccs-docs --check` runs in CI).
4. **The project share is the database.** State is plain JSON inside each project/phase folder on the network drive. There is no separate DB server. A person can always see and back up everything with Explorer.
5. **Zero-install deployment.** Web = one `ccs-server.exe` (UI embedded, mermaid offline). Desktop = self-contained WPF folder with `ccs_engine.dll`. No Docker, Node, database or runtime install on user PCs. Exception: the AI copilot needs the GitHub Copilot CLI on the machine that runs `ccs-server.exe` (bundled by the Rust SDK where possible, see D-10).
6. **Safe on a shared drive.** Every write is atomic and runs under a per-project lock file. Every save checks `rev`, so a stale client cannot overwrite a newer state.
7. **English only.** UI, messages, docs and code are in English.
8. **Test-first for rules.** Every flow rule in this spec has an automated acceptance test (`engine/ccs-engine/tests`). CI must be green before merge.

---

## 2. Specification

### 2.1 Summary
Steel-detailing teams run each project phase (ES-#) through four stages: **1 Intake → 2 Estimating → 3 Production → 4 Release**. CCS guides each phase step by step. It enforces the branches, waits and parallel work in the process diagrams, creates and uses the standard folder tree on the project share, and prevents duplicate assembly/part IDs at release.

Two linked apps, one engine:
- **CCS Web** (`ccs-server.exe`, browser): project management (phases, steps, history, released IDs), **AI copilot** (GitHub Copilot, premium requests) and **PDF review & markup** (PdfCraft).
- **CCS Model** (WPF desktop): **3D model work**. Open the STEP models of a phase, inspect, check and export them (SolidCraft), and complete model-related steps.

### 2.2 User stories & acceptance scenarios

**US-1 Create a phase (P1).** As a detailer, I create a phase from a project location, PRJ-# (optional) and ES-#, so that the standard folders exist and the phase starts at step 1.
- Given the share root is configured, when I create `PRJ-2041 / ES-01`, then `<root>/PRJ-2041/ES-01/` is created with every sub-folder from `folder_layout.json` and `_ccs/lifecycle.json`, and the first open step is *1. Define project scope & phase*.
- Given PRJ-# is blank, then the phase goes under `<root>/_NO-PRJ/<location>/<ES-#>`.
- Given the same PRJ-#/ES-# already exists, then creation is refused (`conflict`).
- Given a name has characters Windows does not allow (`: / \ * ? " < > |`, `CON`, trailing dot), then they are replaced, or the name is refused.

**US-2 Work through the steps (P1).** As a detailer, I see only the steps that are open now, fill in their required fields and complete them.
- Decisions show the branches from the diagram (`Yes`/`No`). Any other choice is refused.
- Required fields are enforced. Numbers are validated (`min`).
- Loops follow the diagram: *Info complete? No → Raise RFI → back to 1.b Review*. *WPS for all welds? No → e-mail for advice → back to 3.b.ii*.
- After a revision (2.c) with quantity available, the flow goes on to quoting (2.d) and does not return to review.

**US-3 Quantity TBD and the OEM take-off (P1).** As an estimator, when quantity is unknown, I continue with `Qty = 1 + TBD` while the OEM take-off runs in parallel.
- Given *Quantity available? = No*, when I complete 2.a.ii, then quantity = 1 (TBD) and a parallel track `SP-01-n` (OEM take-off) starts.
- *Quantity available? = Yes* at 2.c is refused while quantity is TBD. *Wait until quantity is ready* cannot be completed before it arrives.
- When the OEM track records the received quantity, TBD is cleared and the main track can continue.

**US-4 Parallel production outputs (P2).** After *3.c Generate production*, the four outputs (drawings Rev 1, DXF, NC1, cover page) are open at once. *4. Confirm release phase* waits until all four are done.

**US-5 Release without duplicate IDs (P1).** At 4.a the assembly/part IDs are checked against the project's registry (`<project>/_ccs/id-registry.json`) and against each other. Duplicates are refused and listed. At 4.b the IDs are written to the registry and the phase is completed.
- The uniqueness key is PRJ-#, or ES-# when PRJ-# is blank. The same ID in another project is allowed.

**US-6 Hand-offs (P3).** Completing *2.d.iii Create quoting package* records a hand-off to Sales Admin (separate flow) in the phase history.

**US-7 See where a phase is (P2).** The live diagram highlights the current steps (red), waiting steps (dashed) and done steps (green), for the main track and each parallel track. Every process diagram can be viewed.

**US-8 Folder evidence (P3).** Steps that produce files show how many matching files are in their folder (e.g. `.dxf` under `03_Production/DXF`). This is informational and never blocks.

**US-9 Several people at once (P1).** Two people (web or desktop) working on the same share always see each other's changes. A save based on an outdated view is refused with *reload* (`conflict`). A project being written by someone else returns `busy` after 10 s. A lock older than 60 s is treated as abandoned.

**US-10 Run without installing anything (P1).**
- Web: double-click `ccs-server.exe` (settings in `ccs-server.json` next to it). Use it on one PC (`127.0.0.1`) or for the office (`0.0.0.0`).
- Desktop: run `CCS.Model.exe` and pick the share on first start.

**US-11 Web and desktop are linked (P1).**
- Given a phase open in the web app, when I click *Open model in CCS Model*, then CCS Model starts (or comes to front) with that phase and its model folder open (`ccs-model://open?...`).
- Given a phase open in CCS Model, when I click *Open in web*, then the browser opens the same phase (`<webUrl>/#/run/<id>`).
- Given I complete a model step in CCS Model (e.g. *3.a.ii.1 Cross-check against model*), then the web app shows it done after a refresh (same `lifecycle.json`).
- `#/run/<id>`, `#/process`, `#/registry` are stable, bookmarkable web URLs.

**US-12 Review and mark up PDFs in the browser (P1).** As a detailer or PM, I open a phase's shop drawing PDF in the web app, add comments/markups (cloud, arrow, text, highlight, measure) and see others' markups. Markups are stored next to the PDF on the share (XFDF), so the PDF itself is not rewritten. A step that needs review (e.g. 2.b, 3.a) links to the PDF to review.

**US-13 AI copilot in the web app (P2).** As a user, I ask the copilot about my projects and the process ("what is blocking ES-01?", "which phases have quantity TBD?", "draft the WPS advice e-mail for 3.b.iii", "summarise the comments on this drawing"). The copilot reads CCS data through CCS tools only. It **proposes** step completions and e-mails but never completes a step or sends anything without the user's click. Each prompt uses the user's GitHub Copilot premium requests.

**US-14 Work on 3D models on the desktop (P1).** In CCS Model I pick a phase and see the STEP files in its model folder, open a model (SolidCraft), see assemblies/parts, run checks against the phase data (assembly/part IDs, quantity), and write STEP back to the model folder.

### 2.3 Functional requirements
| ID | Requirement |
|---|---|
| FR-001 | Flow edges = solid or `loop_back`. Dashed non-loop edges are hand-offs. Engine: `Edge::is_flow`. |
| FR-002 | Completing a non-decision step activates all of its outgoing flow edges (parallel split). |
| FR-003 | A step is *ready* only if no other active step of the same track can still reach it (join). |
| FR-004 | Terminal nodes (`term`) are passed automatically. A track ends when nothing is active. When the main track ends, the phase is completed and open side tracks are cancelled. |
| FR-005 | A hand-off to a node listed in `step_forms.json › side_tracks` starts a parallel track on that sub-process diagram. Any other hand-off is recorded in `handoffs`. |
| FR-006 | Step guards and effects are defined in `rules.rs` (quantity, GP, WPS, IDs). |
| FR-007 | Field types: `text`, `number` (min), `textarea`, `list` (one per line), `check`. `required` is enforced on the server. |
| FR-008 | Storage layout and naming follow `folder_layout.json`. Folder names are made Windows-safe. |
| FR-009 | Writes: temp file + rename, under `<project>/_ccs/.lock`. Every update re-reads state from disk. |
| FR-010 | `lifecycle.json` carries `schema` and `rev`. `completeStep` with `rev` ≠ current → `conflict`. |
| FR-011 | API methods (HTTP `POST /api/<method>` with a JSON array of args, and FFI `ccs_call`): `getConfig, getProcess, listRuns, getRun, createRun, completeStep, getRegistry, runDiagram, processDiagram`. Response envelope: `{ok,data}` / `{ok:false,error:{kind,message}}`. |
| FR-012 | HTTP API accepts only `application/json` POST (blocks plain cross-site form posts). Body ≤ 1 MB. Static files are compiled in, so there is no path traversal. |
| FR-013 | Each history entry records time, track, node, choice, data and the user name the client supplies. |
| FR-014 | `docs/project_lifecycle.md` is generated by `ccs-docs`. CI fails when it is out of date. |
| FR-015 | **Link contract.** Web → desktop: `ccs-model://open?run=<runId>&folder=<phase folder, relative to the share>[&file=<path relative to the phase>]`. CCS Model registers the `ccs-model` scheme per user (`HKCU\Software\Classes\ccs-model`, no admin) on first start, and a second launch hands the URL to the running instance. Desktop → web: `<webUrl>/#/run/<runId>`, where `webUrl` is a CCS Model setting (default `http://localhost:8080`). Both sides look the phase up by `runId` and fall back to `folder` |
| FR-016 | **Copilot safety.** The copilot gets only CCS tools (read: `listRuns`, `getRun`, `getRegistry`, process, PDF markups; propose: draft text, suggested step data). Copilot's built-in file, shell, git and web tools are disabled. Any write needs the user to click a confirm button in the UI, which calls the normal API with the user's identity |
| FR-017 | **PDF markups** are stored as XFDF next to the PDF (`<name>.pdf.ccs.xfdf`) with author and time per markup. Concurrent edits use the same lock/rev rules as `lifecycle.json` |

### 2.4 Key entities
- **Phase run** (`lifecycle.json`): id, location, prj, es, scope, status, `fields` {quantity, quantityTBD, gp, wps[], assemblies[], parts[], weldCount, quotingPackage}, `tracks[]` {id, diagram, active[], status}, `history[]`, `handoffs[]`, rev, schema.
- **ID record** (`id-registry.json`): key, kind (assembly|part), id, runId, es, at.
- **Definitions**: process (diagrams/nodes/edges), forms (fields per step, side tracks), layout (folders, evidence).

### 2.5 Success criteria
| ID | Criterion |
|---|---|
| SC-001 | Every scenario in 2.2 is covered by an automated test (Rust 16 + .NET 4) and passes in CI. |
| SC-002 | A new user is running the web app within 2 minutes of unzipping: edit one JSON line, double-click. |
| SC-003 | No lost update when two clients complete steps on the same phase (rev check and lock tested). |
| SC-004 | Changing the folder layout or a step's fields needs no code change (JSON only). |

### 2.6 Clarifications
| Date | Question | Answer |
|---|---|---|
| 2026-12-02 | What does "create the project" mean? | Both: process docs in the repo **and** an app that runs the life cycle. |
| 2026-12-02 | Architecture split? | Separate web UI, desktop UI and engine. |
| 2026-12-02 | Where is project data? | The folder/file tree on the network drive. |
| 2026-12-02 | Technology? | Web without Docker. Desktop in **WPF**. Engine in **Rust**. |
| 2026-12-02 | Where does the web app run? | Both: one office server and per-user local. |
| 2026-12-02 | Language? | English only (no bilingual UI/docs). |
| *open* | Real folder tree of the share? | Sample layout used (`01_Intake … 04_Release`). Replace `process/folder_layout.json` when the real tree is known. |
| 2026-12-02 | Who does what: web or desktop? | Web = project management, AI, PDF review/markup. Desktop (WPF) = 3D model work. **Not two copies of the same app**, but linked to each other |
| 2026-12-02 | Which AI? | GitHub **Copilot (premium)**, embedded with the GitHub Copilot SDK |
| 2026-12-02 | Who works on the repo now? | The user + GPT (desktop/model work in the main checkout) + Claude (web, links, spec; branch `claude/web-ai-links`) |
| *open* | Authentication on the LAN web server? | None yet. The user name is free text. See risk R-1. **Now also needed for Copilot** (per-user GitHub sign-in, W-1/A-1) |
| *open* | Copilot billing: per user (each signs in with GitHub) or one org/service account? | Proposed: per user via a GitHub OAuth app, so premium requests are counted per person |

---

## 3. Plan

### 3.1 Technical context
| | |
|---|---|
| Engine | Rust 2021, crates `serde`, `serde_json`, `chrono`, `uuid`. Workspace `engine/` |
| Web | `ccs-server` (Rust, `tiny_http`, 8 worker threads). UI = plain HTML/JS in `web/`, embedded with `include_bytes!`. Mermaid 11 (`web/vendor/mermaid.min.js`, MIT) |
| Desktop | **CCS Model**: WPF .NET 8 (`net8.0-windows`), MVVM without frameworks, P/Invoke to `ccs_engine.dll`. 3D via SolidCraft (adapter `ccs-model`); viewer technology decided in spike T-051 |
| AI | [GitHub Copilot SDK](https://github.com/github/copilot-sdk) (GA 2026-06), Rust crate `github-copilot-sdk`, inside `ccs-server`. CCS methods exposed as custom tools. Each prompt counts against the user's premium requests |
| Storage | JSON files on SMB share. Lock file + atomic rename + `rev` |
| Tests | `cargo test` (engine, server, FFI), xUnit against the real DLL, Playwright smoke run during development |
| CI | GitHub Actions: Linux (clippy `-D warnings`, tests, docs check) → Windows (release build, .NET tests, WPF publish, zips; GitHub Release on `v*` tags) |
| Targets | Windows 10/11 x64. The engine also builds on Linux/macOS |
| 3D / STEP | [SolidCraft](https://github.com/tangency-labs/solidcraft) (Rust CAD kernel, STEP/IGES in & out), submodule `third_party/solidcraft` |
| PDF review | [PdfCraft](https://github.com/storytold/pdfcraft) (Rust PDF engine: annotations, XFDF, measure, compare), submodule `third_party/pdfcraft` |

### 3.2 Constitution check
| Principle | Status |
|---|---|
| 1 One engine | ✅ HTTP and FFI both call `Service::call_envelope` |
| 2 Own job, linked | ⏳ Web side done (T-060). Desktop rework in progress (T-061, T-062) |
| 3 Process is data | ✅ 3 JSON files. Docs check in CI |
| 4 Share is DB | ✅ `store.rs` |
| 5 Zero-install | ✅ single exe / self-contained WPF. ⚠️ Copilot CLI needed on the server for AI (R-9) |
| 6 Safe on share | ✅ lock + atomic + rev, tested |
| 7 English | ✅ |
| 8 Tests | ✅ engine/server/FFI. No automated UI tests for CCS Model yet |

### 3.3 Project structure
```text
process/                     source of truth (JSON)
  project_lifecycle_process.json   flow: diagrams, nodes, edges
  step_forms.json                  fields per step, side tracks
  folder_layout.json               folder tree on the share, evidence folders
docs/project_lifecycle.md    generated – do not edit
engine/                      Rust workspace
  ccs-engine/                library: process, workflow, rules, store, service, mermaid (+ tests/)
  ccs-server/                ccs-server.exe – web app (API + embedded UI)
  ccs-ffi/                   ccs_engine.dll – C ABI for WPF
  ccs-docs/                  regenerates docs/project_lifecycle.md
web/                         web UI (no build step), embedded into ccs-server.exe
desktop/                     WPF solution
  Ccs.Engine/                P/Invoke wrapper (EngineClient)
  Ccs.Engine.Tests/          xUnit against ccs_engine.dll
  Ccs.Desktop/               CCS Model – WPF 3D model app (CCS.Model.exe)
deploy/                      files shipped in CCS-Web.zip
third_party/                 pinned submodules (not edited here)
  solidcraft/                3D model engine – STEP in/out
  pdfcraft/                  PDF review & markup
.github/workflows/ci.yml
```

### 3.4 Data on the share
```text
<root>/
  PRJ-2041/
    _ccs/id-registry.json         released IDs (whole project)
    _ccs/.lock                    present only while someone writes
    ES-01/
      _ccs/lifecycle.json         phase state
      01_Intake/RFI/
      02_Estimating/{Shop Drawing Rev0 IFA, Cover Page, Quoting}/
      03_Production/{Shop Drawing Signed, Drawings Rev1 IFF, DXF/{Single,Nested}, NC1, Cover Page, WPS}/
      04_Release/
  _NO-PRJ/<location>/<ES-#>/...   phases without PRJ-#
```

### 3.5 Risks
| ID | Risk | Mitigation |
|---|---|---|
| R-1 | LAN web server has no login, so anyone on the network can complete steps | Bind to `127.0.0.1` by default. Office mode is opt-in. Add Windows auth (T-040) |
| R-2 | SMB rename/lock semantics vary across NAS vendors | Lock timeout and stale-lock recovery. Test on the real share (T-031) |
| R-3 | Scanning a big share on every list can be slow | Scan depth is limited by the layout. Add an index file if needed (T-041) |
| R-4 | WPF not compiled in the authoring environment (no .NET on Linux) | Windows CI job builds and runs .NET tests on every push |
| R-5 | SolidCraft/PdfCraft are young and change daily. Upstream API breaks | Pinned commits. CCS talks to them through its own adapter crates (D-8). Fork into the org if upstream stalls or diverges |
| R-6 | SolidCraft is large (~840 MB) and pins Rust 1.99.1 | Kept out of the CCS workspace and out of normal CI. A separate CI job builds it only when the adapter changes |
| R-7 | SolidCraft brand licence | Do not use the SolidCraft name, logo or icons as CCS branding (`third_party/README.md`) |
| R-8 | Copilot sends project data (names, step data, PDF text) to GitHub's AI service | Confirm with management/clients that this is allowed. Send only what the question needs. Tools are read-only by default (FR-016). BYOK (own model key) is possible later |
| R-9 | Copilot needs the Copilot CLI, a Copilot subscription per user, and premium-request quota | Bundle the CLI with the server where the Rust SDK allows. Show remaining quota and errors clearly. Copilot is optional: the app works without it |
| R-10 | Two AI agents (GPT, Claude) editing the same repo at once | Separate branches/worktrees per agent, PRs into `main`, ownership per folder (section 6) |

---

## 4. Tasks

`[P]` = can run in parallel. ✅ done · ⏳ in progress · ☐ todo

### Phase 1 – Setup
- ✅ T-001 Repo layout, `.gitignore`, CI workflow
- ✅ T-002 Process JSON as source of truth (English-only keys). `step_forms.json`, `folder_layout.json`
- ✅ T-003 `ccs-docs` generator. Output identical to the original EN Mermaid file

### Phase 2 – Engine (US-1…US-9)
- ✅ T-010 Process model + definitions with overrides (`process.rs`)
- ✅ T-011 Workflow: create, pending, complete, join, auto-advance, side tracks (`workflow.rs`)
- ✅ T-012 Rules: quantity/TBD, GP, WPS, ID duplicates (`rules.rs`)
- ✅ T-013 Folder store: layout, safe names, lock, atomic write, rev, registry, evidence (`store.rs`)
- ✅ T-014 Service dispatcher + envelope (`service.rs`)
- ✅ T-015 [P] Mermaid for docs + live state (`mermaid.rs`)
- ✅ T-016 Acceptance tests: workflow (7), service/store (8), FFI (1)

### Phase 3 – Web (US-7, US-10)
- ✅ T-020 `ccs-server.exe`: settings (args > env > json), embedded UI, JSON-only API, opens browser
- ✅ T-021 Web UI: phases, create, step forms, evidence, history, live diagrams, process, registry, user name, conflict reload
- ✅ T-022 Browser smoke test (Playwright, during development)

### Phase 4 – Desktop (US-10)
- ✅ T-025 `ccs_engine.dll` C ABI (`ccs-ffi`), panic-safe
- ✅ T-026 `Ccs.Engine` P/Invoke wrapper + xUnit tests
- ✅ T-027 WPF app: share picker, phases, create, dynamic step forms, evidence → open folder, history, diagrams (WebView2), registry, process
- ✅ T-028 First green Windows CI run (run 46803763718): .NET tests vs. real DLL pass, WPF publishes, zips uploaded

### Phase 5 – 3D model & PDF review
- ✅ T-050 Add SolidCraft and PdfCraft as shallow pinned submodules (`third_party/`), with licence notes
- ☐ T-051 Spike `ccs-model`: read a `.stp` with SolidCraft (library or `solidcraft-cli`), return assemblies/parts/bodies as JSON. Write a STEP back out → **Dev 2 (Model)**
- ☐ T-052 Spike `ccs-pdf`: open a shop-drawing PDF with PdfCraft, list and add comments/markups, export and import XFDF, **in the web app** (PdfCraft has a web/wasm build: `apps/pdfcraft-web`) → **Dev 3 (PDF)**
- ☐ T-053 Process: decide where STEP and PDF review sit in the flow (e.g. 2.b review of the Prelim SD, 3.a comments, 3.a.ii.1 model cross-check) and the folders/evidence they use → **Dev 1 (Platform)** with Dev 2 + Dev 3
- ☐ T-054 Engine API, one service module per slice: `model.*` methods → **Dev 2**, `pdf.*` methods → **Dev 3**, each with tests
- ☐ T-055 CI job (path filter `third_party/**`, `engine/ccs-model/**`, `engine/ccs-pdf/**`): build the adapters with `submodules: true` → **Dev 1 (Platform)**

### Phase 6 – Roles split & links (D-9)
- ✅ T-060 Web deep links `#/run/<id>`, `#/process`, `#/registry` (browser back/forward work) + *Open model in CCS Model* button (`ccs-model://`) → Claude, branch `claude/web-ai-links`
- ⏳ T-061 Desktop → **CCS Model**: drop the duplicated workflow UI, keep phase picker + model files (`00_Model`, `listModelFiles`) → GPT, main checkout
- ☐ T-062 CCS Model: register `ccs-model:` URL scheme per user, single instance, handle `open?run=&folder=&file=`; *Open in web* button with `webUrl` setting → **Dev 2 (Model)**
- ☐ T-063 CCS Model: complete model steps (e.g. `detailed:c4`) from the desktop through the engine → **Dev 2 (Model)**

### Phase 7 – AI copilot (web)
- ☐ T-070 Spike: `github-copilot-sdk` inside `ccs-server`, one chat session per user, streaming to the browser (SSE) → **Dev 4 (AI)**
- ☐ T-071 CCS tools for Copilot (read-only + *propose*). Disable built-in fs/shell/git/web tools. Tests that tools cannot write → **Dev 4 (AI)**, reviewed by Dev 1
- ☐ T-072 GitHub sign-in (OAuth app) → per-user Copilot token + user name for the history (shared with W-1) → **Dev 1 (Platform)**
- ☐ T-073 Copilot panel in the web UI: chat, cited CCS data, *apply* buttons for proposals → **Dev 4 (AI)**
- ☐ T-074 Prompt + eval set: 20 real questions with expected answers, run on every change of tools/prompts → **Dev 4 (AI)**

### Phase 8 – Polish / next
- ☐ T-030 Manual WPF checklist on Windows: first-run picker, create phase, OEM track, conflict message, open folder → **Dev 3 / D-1**
- ☐ T-031 Try on the real network share. Replace `folder_layout.json` with the real tree → **Dev 4 / P-1 + Dev 1 / E-2**
- ☐ T-040 Windows authentication (or reverse proxy) for office mode → **Dev 2 / W-1**
- ☐ T-041 Optional index for large shares → **Dev 1 / E-4**
- ☐ T-042 Installer / auto-update for WPF (MSIX or simple zip) → **Dev 3 / D-4**

---

## 5. How to work on this repo

```bash
# engine + server + dll (any OS)
cd engine
cargo test --workspace
cargo clippy --workspace --all-targets -- -D warnings
cargo run -p ccs-docs                     # after editing process/*.json
cargo run -p ccs-server -- --root /path/to/share --web-dir ../web   # UI from disk while editing web/

# desktop (Windows)
cd engine && cargo build --release -p ccs-ffi
cd ../desktop && dotnet test Ccs.Engine.Tests && dotnet run --project Ccs.Desktop
```

Change checklist (every PR):
1. Update the spec (sections 2–4) if behaviour changes.
2. Add or adjust tests.
3. `cargo run -p ccs-docs` if `process/*.json` changed.
4. Add a Changelog entry below.

---

## 6. Team & work split (4 people)

### 6.0 Why this split
The first split was by **layer** (engine / web / desktop / process). Every feature then needed 2–3 people, for example Dev 1 for the Rust adapter, Dev 2 for the web UI and Dev 4 for the process. Everyone waited on Dev 1, and everyone edited `service.rs` and `web/app.js`.

The split is now by **feature slice** (D-11). The product has four parts, and each person owns one **end to end**: Rust adapter, API methods, UI, tests and docs for that part. One person delivers a feature alone, and handoffs happen only at the published contracts.

| Slice | Owner | Delivers to users | Owns (folders / files) | Skills |
|---|---|---|---|---|
| **Platform & Projects** | **Dev 1** | Phases and steps, sign-in, released IDs, deep links (web side), the folder tree on the share, releases | `engine/ccs-engine` (core), `ccs-ffi`, `ccs-docs`, `ccs-server` (core), `web/` shell + projects pages, `process/`, `deploy/`, `.github/` | Rust, JS, ops |
| **3D Model** | **Dev 2** | CCS Model desktop app: open the STEP files of a phase, view, check, export, complete model steps | `engine/ccs-model` (SolidCraft adapter), `service/model.rs`, `desktop/` | Rust, C#/WPF, 3D |
| **PDF Review** | **Dev 3** | Review and markup of shop drawings in the browser, markups stored on the share | `engine/ccs-pdf` (PdfCraft adapter), `service/pdf.rs`, `web/review/` | Rust, JS, PDF |
| **AI Copilot** | **Dev 4** | Copilot chat panel in the web app: answers from CCS data, drafts, proposals | `engine/ccs-ai` (Copilot SDK + CCS tools), `service/ai.rs`, `web/ai/`, prompts + eval set | Rust, JS, LLM/prompting |

**Contracts between slices.** Only these are shared, and each has one owner:
- Core API + `lifecycle.json` + folder layout: **Dev 1**. Slices read them and request changes by PR or issue.
- Link contract web ↔ CCS Model (FR-015): **Dev 1** (web side) and **Dev 2** (desktop side). Changed only together.
- Markup data (XFDF next to the PDF, FR-017): **Dev 3**. The AI reads it.
- Copilot tool list (FR-016): **Dev 4**. Any tool that writes needs Dev 1's review.

**Pairing.** **Dev 1 ↔ Dev 4** (AI needs sign-in and core data, Dev 1 reviews every write tool) and **Dev 2 ↔ Dev 3** (both wrap a Rust third-party engine, so they share adapter patterns, CI with submodules and upstream bumps). Each pair reviews the other's PRs, so nobody is a single point of failure.

**AI agents.** GPT and Claude each pick up tasks inside one slice at a time, on that slice's branch, and the slice owner reviews.

### 6.1 Day 1–2: remove the bottlenecks (Dev 1, before anything else)
- ☐ X-1 Split `service.rs` into `service/core.rs` (Dev 1) + `service/model.rs`, `service/pdf.rs`, `service/ai.rs`. Each module registers its own methods (`model.*`, `pdf.*`, `ai.*`), so slices never edit the same file.
- ☐ X-2 Split `web/app.js` into `web/shell.js` (router, nav, API client) + `web/projects/`, `web/review/`, `web/ai/`. The shell loads each slice's page module.
- ☐ X-3 `docs/api.md` for the core methods, checked by a test (was E-1).
- ☐ X-4 `CODEOWNERS` from the table above (needs the 4 GitHub usernames), and branch protection: CI green + 1 review.
- ☐ X-5 CI job for the adapters with submodules, path-filtered (T-055).

### 6.2 Sprint 1 (2 weeks) – one walking skeleton per slice
Sprint goal: **at the demo, each slice shows a thin feature working end to end on the real share.**

**Dev 1 – Platform & Projects**
- ☐ X-1…X-5 above
- ☐ P-1 Real folder tree of the share → `process/folder_layout.json` (incl. model and PDF folders). Run the store tests on the real NAS (T-031, R-2)
- ☐ P-2 GitHub sign-in (T-040 + T-072): user name in the history, and the per-user token that Dev 4 needs
- ☐ P-3 Phases page: search/filter, auto-refresh. `ccs-server` as a Windows service
- ☐ P-4 T-053 with Dev 2 + Dev 3: which steps link to a PDF review or to model work (`step_forms.json`)
- **Demo:** sign in, find a phase, deep link to it, release v0.2 zips

**Dev 2 – 3D Model**
- ☐ M-1 Finish the CCS Model shell (GPT's T-061): phase picker + model files
- ☐ M-2 `ccs-model` spike (T-051): read STEP with SolidCraft → assemblies/parts JSON, expose `model.summary` via `ccs_engine.dll`
- ☐ M-3 3D view in WPF (SolidCraft mesh data → viewport, or host SolidCraft's viewer). Decide by the end of week 1 and record it as an ADR
- ☐ M-4 Links, desktop side (T-062): `ccs-model:` scheme, single instance, *Open in web*
- **Demo:** *Open model in CCS Model* on the web, then the model opens with its part list. Complete *3.a.ii.1 Cross-check*, then the step shows done in the web app

**Dev 3 – PDF Review**
- ☐ R-1 `ccs-pdf` spike (T-052): page count/text, markups ↔ XFDF on the share with lock + rev (FR-017)
- ☐ R-2 Review page `#/run/<id>/review/<file>`: PdfCraft web viewer, add/edit comment, cloud, arrow, text
- ☐ R-3 Step integration: steps that need review (2.b, 3.a) show *Review PDF* and the open-markup count
- **Demo:** open the Prelim SD of a phase, add 2 markups, a colleague sees them after a refresh

**Dev 4 – AI Copilot**
- ☐ A-1 `ccs-ai` spike (T-070): Copilot SDK in `ccs-server`, one session per user, streaming (SSE). Use a dev token until P-2 lands
- ☐ A-2 CCS tools (T-071): read-only `listRuns`, `getRun`, `getRegistry`, process. Built-in fs/shell/git/web tools off. Test that no tool can write
- ☐ A-3 Chat panel `web/ai/` (T-073) with links to the phases it cites
- ☐ A-4 Eval set (T-074): 20 real questions from the team, run in CI. Data approval for Copilot (R-8)
- **Demo:** ask "which phases are blocked and why?" and get a correct answer with links

### 6.3 Dependencies (few, by design)
```text
X-1/X-2 split files (Dev 1, day 1-2) ─▶ every slice works in its own files
P-1 real folder tree ─▶ M-1 model folder, R-1 PDF folders
P-2 sign-in ─────────▶ A-1 per-user Copilot (dev token until then)
M-2 ccs-model ─▶ M-3 3D view ─▶ demo
R-1 ccs-pdf ───▶ R-2 review page ─▶ R-3 step links
R-1 XFDF format ─▶ A-2 (week 2: AI can read markups)
link contract: Dev 1 (web) ⇄ Dev 2 (desktop)
```

### 6.4 Working agreement
- Branch per task, named after the slice: `platform/p-2-sign-in`, `model/m-2-ccs-model`, `review/r-2-viewer`, `ai/a-1-copilot`. Small PRs into `main`. CI green + 1 review (from the pair partner, or the contract owner if a contract changes).
- **AI agents** (GPT, Claude) work on their own branch/worktree, never in a checkout someone else is using, and merge through PRs.
- **Stay in your slice's files.** To change a contract, open a small PR to its owner first.
- **No duplicate features across web and desktop** (D-9). Shared logic goes in the engine.
- Every behaviour change updates sections 2–4 and adds one line under **Changelog › Unreleased**, tagged with the task id.
- 15-minute sync twice a week: contract changes, blockers, demo readiness. Sprint demo every 2 weeks.

---

## 7. Decisions (ADR log)
| # | Date | Decision | Why |
|---|---|---|---|
| D-1 | 2026-12-02 | Rust engine shared via HTTP (web) and C ABI (WPF) | One rule set. Single-file deploy. User choice |
| D-2 | 2026-12-02 | JSON files on the share instead of a DB server | User requirement: project data = folder tree on the network drive. Nothing to install |
| D-3 | 2026-12-02 | Generic `Service::call(method, args)` instead of per-endpoint REST | One place to add a method. Web and desktop share the same data rules (their features differ, D-9) |
| D-4 | 2026-12-02 | Mermaid rendered client-side (browser / WebView2) from engine-generated text | Same diagrams as the docs. No graph layout code to maintain |
| D-5 | 2026-12-02 | Optimistic `rev` check + per-project lock file | Works on SMB without a server. Prevents lost updates |
| D-6 | 2026-12-02 | Node.js prototype removed | Superseded by the Rust engine (D-1). Its tests were ported 1:1 |
| D-11 | 2026-12-02 | Team split by **feature slice** (Platform & Projects / 3D Model / PDF Review / AI Copilot), each owned end to end; service and web split into per-slice modules | Removes the Dev 1 bottleneck and the shared hot files. One person can deliver a feature alone. Pairs 1↔4 and 2↔3 share real work, not just reviews. Supersedes D-7 |
| D-9 | 2026-12-02 | **Split app roles instead of parity**: web = project management + AI + PDF review; desktop (CCS Model, WPF) = 3D model work. Linked by shared phase data and deep links (FR-015). Supersedes the parity rule in the earlier team split and principle 1's "same features" reading | User decision. Each tool goes where it works best (browser for collaboration/review, desktop GPU app for 3D). Half the UI work |
| D-10 | 2026-12-02 | AI = **GitHub Copilot SDK** inside `ccs-server`, CCS data only through custom read/propose tools, built-in tools off, per-user GitHub sign-in | User choice (Copilot premium). The SDK provides the agent loop, streaming and tools and has a Rust crate. Per-user auth bills each user's premium requests and keeps an audit trail |
| D-8 | 2026-12-02 | SolidCraft (3D/STEP) and PdfCraft (PDF review/markup) as shallow submodules pinned to a commit. CCS reaches them only through adapter crates `ccs-model` / `ccs-pdf`. `ccs-engine` never links them | Both are Rust and MIT/Apache, so they fit the engine. Submodules keep the upstream link without copying ~900 MB. Adapters keep the core engine small and isolate upstream API churn. Fork into the org later if CCS needs changes |
| D-7 | 2026-12-02 | ~~Superseded by D-11.~~ Team split by architecture boundary (engine / web / desktop / process+QA) with single owners for the API and process contracts | Parallel work with few merge conflicts. Clear owner for every shared interface |

---

## 8. Changelog

### Unreleased
- [D-11] Team split redone by feature slice: Dev 1 Platform & Projects, Dev 2 3D Model, Dev 3 PDF Review, Dev 4 AI Copilot. Each owns adapter + API module + UI + tests. Day-1 tasks X-1…X-5 remove the shared hot files (`service.rs`, `web/app.js`). One end-to-end demo per slice in sprint 1. Task owners in phases 5–7 updated.
- [D-9] App roles split: web = project management + AI copilot + PDF review; desktop = CCS Model (3D). Linked via shared data and deep links. Spec: principle 2, US-11…US-14, FR-015…FR-017, risks R-8…R-10, phases 6–7, team split rewritten (no parity, review pairs 1↔3 and 2↔4).
- [T-060] Web deep links (`#/run/<id>`, `#/process`, `#/registry`, browser back/forward) and an *Open model in CCS Model* button (`ccs-model://open?run=…&folder=…`).
- [T-050] Added submodules `third_party/solidcraft` (tangency-labs/solidcraft @ `6d4810c`) and `third_party/pdfcraft` (storytold/pdfcraft @ `07e39ad`), plus `third_party/README.md` (roles, licences, brand restriction, update procedure). Added D-8, R-5…R-7 and Phase 5 tasks T-051…T-055.
- [P-4] Fixed XML comment in `desktop/Directory.Build.props` that broke the first Windows CI build.
- [D-1] Fixed WPF compile error in `DiagramView` (a single `_` lambda parameter is not a discard). First fully green CI: Linux checks, .NET tests against `ccs_engine.dll`, WPF publish, `CCS-Web.zip` + `CCS-Desktop.zip` artifacts.
- Added section 6 *Team & work split* (4 roles, sprint 1 backlog, dependencies, working agreement).

### 2026-12-02 — v0.1.0 (initial)
- Added process sources from the uploaded files (`project_lifecycle_EN.md`, `_VI.md`, `project_lifecycle_process.json`). Converted to English-only keys (`label`, `title`, `condition`).
- Added `docs/project_lifecycle.md`, generated by `ccs-docs` (byte-identical to the uploaded EN file).
- Added Rust engine (`ccs-engine`): workflow, rules, folder store on the share, service dispatcher, Mermaid.
- Added `ccs-server.exe` (web app, embedded UI, no Docker/Node/.NET) and `web/` UI.
- Added `ccs_engine.dll` (`ccs-ffi`) and the WPF desktop solution (`desktop/`).
- Added CI: Linux checks → Windows build, .NET tests, zips (`CCS-Web.zip`, `CCS-Desktop.zip`).
- Process notes: a Node.js/Electron prototype was built first and replaced the same day after the requirements changed (separate web/desktop/engine, WPF, Rust, share as DB, English only). Two UI bugs found in its browser tests (overlapping renders; a diagram selector that also matched step forms) are fixed in `web/app.js`.
