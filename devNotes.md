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
- **CCS Web** (`ccs-server.exe`, browser): project management (phases, steps, history, released IDs), **output review with AI** (PdfCraft markup + GitHub Copilot checks) and **notes** (team knowledge that is stored and retrieved to prevent repeat mistakes).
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

**US-13 AI reviews the outputs in its own parallel track (P1).** The AI review is a separate flow (**SP-08**) that runs **alongside** the main flow, like the OEM take-off (SP-01). It collects the inputs, reviews the output, and a person decides on the findings.
- **Start.** When an output is produced, its review track starts automatically (`review_triggers`):
  - *2.a.iii Cover Page* done → `AI-prelim-sd` (Prelim SD Rev 0 + Cover Page)
  - *2.d.iii Quoting package* done → `AI-quoting`
  - *3.c Generate production* done → `AI-production` (drawings Rev 1, DXF, NC1, Cover Page)
- **Parallel.** The main flow does not wait. People keep working while the AI runs.
- **Inputs.** The AI collects the phase data, scope, RFIs, comments, `model.summary` and the notes that apply. The output folders come from the trigger (`dirs`).
- **Gate.** Only the steps where an output leaves the team wait for its review (`review_gates`): *2.e Combine & send* waits for `prelim-sd` + `quoting`, and *4. Confirm release* waits for `production`. If a review is not finished, the step needs a **waiver reason**, which is recorded in the history with the waived review ids.
- **Who does what.** Steps of type `ai` (collect inputs, AI review) are done only by the AI worker (user `ai:*`). The AI can never complete a person's step. The engine enforces both.
- **Re-review.** If blocking findings stay open, the output is fixed in the main flow and the AI reviews it again (loop *a5 → a2*).
- In the review step, the AI compares the output with the phase data (quantity, WPS list, assembly/part IDs, revision), the model summary (`model.*`) and the **notes that apply** (US-15), and returns findings.
- Each finding has a severity, a reason and a source (data field, note id, page). It is shown as a **proposed PDF markup** on the right page.
- The checker accepts or rejects each finding. Only accepted findings become markups (XFDF, FR-017). The AI never edits the PDF, completes a step or sends anything by itself (FR-016).
- A rejected finding can be saved as a note ("not an issue because …"), so the AI does not raise it again.
- Each AI run uses the user's GitHub Copilot premium requests. The run (inputs, findings, decisions) is stored with the phase for audit.

The AI can also answer questions in a chat panel ("what is blocking ES-01?", "draft the WPS advice e-mail") with the same tools and rules.

**US-14 Work on 3D models on the desktop (P1).** In CCS Model I pick a phase and see the STEP files in its model folder, open a model (SolidCraft), see assemblies/parts, run checks against the phase data (assembly/part IDs, quantity), and write STEP back to the model folder.

**US-15 Notes that prevent repeat mistakes (P1).** As a team, we write down what we learn (client requirements, past mistakes, decisions, checklist items) once, and CCS brings it back at the moment it matters.
- **Store.** Anyone adds a note with a scope (global / client / project / phase / step / file), tags (step key such as `detailed:c6`, client, topic, assembly/part ID) and a kind (`lesson`, `check`, `decision`, `issue`). Accepted review findings and rejected AI findings can become notes in one click.
- **Retrieve at the step.** When a step is open, its form shows the notes that match: the same step key, project, client and global. Example: *"Client ABC: WPS number must also be on the cover page (lesson from PRJ-1988)."*
- **Must-check notes.** A `check` note marked *must acknowledge* has to be ticked before its step can be completed. The tick is recorded in the history with the user and time.
- **Retrieve for AI.** The AI review and the chat search notes through a `notes.search` tool and cite note ids in their findings.
- **Search.** Full-text search with filters, from any page. Notes are readable files on the share (FR-018), so they also work without the app.
- **Keep them useful.** Notes have an owner and a *review by* date. Stale or superseded notes are hidden from steps but stay searchable.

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
| FR-016 | **Copilot safety.** The AI may complete only `ai` steps of its own review tracks (FR-020). The copilot gets only CCS tools (read: `listRuns`, `getRun`, `getRegistry`, process, PDF markups; propose: draft text, suggested step data). Copilot's built-in file, shell, git and web tools are disabled. Any write needs the user to click a confirm button in the UI, which calls the normal API with the user's identity |
| FR-020 | **AI review tracks.** `step_forms.json › review_triggers` maps a step to `{review, label, dirs}`. Completing that step starts a track `AI-<review>-<n>` on diagram SP-08 with that context. `review_gates` maps a step to review ids. Completing it needs the latest track of each review to be done, or `data.reviewWaiver` (recorded with `waivedReviews`). `getRun` shows `actor` per pending step and `reviewsOpen` on gate steps. Node type `ai` = AI worker only (`user` starts with `ai:`), and `ai:` users may only complete `ai` nodes |
| FR-018 | **Notes storage.** One Markdown file per note with YAML front matter (`id, kind, scope, tags[], steps[], client, project, author, created, reviewBy, mustAck, status, supersedes`), in `<root>/_ccs/notes/` (global and client notes) and `<project>/_ccs/notes/` (project, phase, step and file notes). Written with the same lock + atomic rules. An index file speeds up search and can always be rebuilt from the notes |
| FR-019 | **Notes at steps.** `getRun` returns the notes that match each pending step, ranked by scope (step > phase > project > client > global). `completeStep` refuses a step while it has unacknowledged must-check notes, and records each acknowledgement in the history |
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
| R-11 | Notes go stale or become noise, so people stop reading them | Owner + *review by* date, superseded notes hidden from steps, ranking by scope, must-check reserved for real blockers. Dev 4 reviews the note quality each sprint |
| R-12 | AI review misses an error, or people trust it too much | AI findings are proposals, and a human checker signs off. The eval set with known errors measures the miss rate. Must-check notes keep a deterministic safety net |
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

### Phase 7 – AI review of outputs (web) → **Dev 3 (Review & AI)**
- ☐ T-070 Spike: `github-copilot-sdk` inside `ccs-server`, one session per user, streaming (SSE)
- ☐ T-071 CCS tools for the AI: read-only `run`, `registry`, `model.summary`, `pdf.text/pages`, `notes.search`, plus *propose* (findings, drafts). Built-in fs/shell/git/web tools off. A test proves no tool can write (reviewed by Dev 1)
- ☐ T-072 GitHub sign-in (OAuth app): per-user Copilot token + user name for the history → **Dev 1**
- ☐ T-073 Review run: pick an output (PDF/DXF/NC1/model) → findings with severity, source and page → proposed markups → accept/reject → XFDF + audit record
- ☐ T-074 Review checklists per output type (Prelim SD, drawings Rev 1, cover page, DXF/NC1) built from `check` notes. Eval set: 20 real outputs with known errors, run in CI on every prompt/tool change
- ✅ T-076 AI review as a parallel track: SP-08 diagram, `review_triggers` (2.a.iii, 2.d.iii, 3.c), `review_gates` (2.e, 4) with waiver, actor rules for `ai` steps, UI states (*AI is reviewing…*, waiver box) + tests → Claude, branch `claude/web-ai-links`
- ☐ T-077 AI review worker in `ccs-server`: picks up pending `ai` steps, collects inputs (a1), runs the Copilot review (a2), writes findings as proposed markups and completes its steps as `ai:copilot`. Retries, timeouts, quota errors → visible on the track
- ☐ T-075 Chat panel (questions, drafts) on the same tools

### Phase 9 – Notes (knowledge that prevents mistakes) → **Dev 4 (Notes & Quality)**
- ☐ T-090 Note files + index on the share (FR-018). API `notes.add/update/search/forStep/ack`
- ☐ T-091 Notes in step forms, ranked. Must-check acknowledgement blocks completion (FR-019)
- ☐ T-092 Notes page: search, filters, owner, *review by*, superseded. One-click "save as note" from a review finding
- ☐ T-093 `notes.search` tool for the AI (relevance: tags + step + full text). Tests with sample notes
- ☐ T-094 Seed the notes: interview detailers/checkers, import known client requirements and past mistakes (≥ 30 notes before go-live)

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
cargo run --manifest-path ../web/server/Cargo.toml -- --root /path/to/share --web-dir ../web   # UI from disk while editing web/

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
Each person owns one **feature slice end to end**: Rust adapter, API module, UI, tests and docs (D-11). Two changes from the user on 2026-12-02 shape the slices (D-12):
1. **Output review and AI go to one person.** AI is used *to review the results*, so the review UI, the markups and the AI checks form one feature.
2. **Notes become their own slice.** Storing and retrieving the team's knowledge is how CCS prevents repeat mistakes. Steps show the notes at the right moment, and the AI cites them.

| Slice | Owner | Delivers to users | Owns (folders / files) | Skills |
|---|---|---|---|---|
| **Platform & Projects** | **Dev 1** | Phases and steps, sign-in, released IDs, deep links (web side), the folder tree on the share | `engine/ccs-engine` (core), `ccs-ffi`, `ccs-docs`, `ccs-server` (core), `web/` shell + projects pages, `process/`, `deploy/` | Rust, JS |
| **3D Model** | **Dev 2** | CCS Model desktop app: open the STEP files of a phase, view, check, export, complete model steps, `model.summary` for the AI | `engine/ccs-model` (SolidCraft), `service/model.rs`, `desktop/` | Rust, C#/WPF, 3D |
| **Review & AI** | **Dev 3** | Output review in the browser: PDF markup (PdfCraft) **and** AI checks of drawings, cover page, DXF/NC1 and model, with accept/reject. Chat panel | `engine/ccs-pdf` (PdfCraft), `engine/ccs-ai` (Copilot SDK + tools), `service/pdf.rs`, `service/ai.rs`, `web/review/`, `web/ai/`, prompts + eval set | Rust, JS, PDF, LLM |
| **Notes & Quality** | **Dev 4** | Notes: store, search, show at steps, must-check acknowledgement, `notes.search` for the AI. Plus test data, acceptance tests and releases | `engine/ccs-notes`, `service/notes.rs`, `web/notes/`, note seeds, `.github/`, release process | Rust, JS, QA, domain knowledge |

**Contracts between slices** (one owner each):
- Core API, `lifecycle.json`, folder layout: **Dev 1**
- Link web ↔ CCS Model (FR-015): **Dev 1** (web) + **Dev 2** (desktop)
- `model.summary` JSON (what the AI checks against): **Dev 2**
- Markups XFDF (FR-017) and the AI tool list (FR-016): **Dev 3**. Any write tool is reviewed by Dev 1
- Note format, scopes and `notes.search` (FR-018, FR-019): **Dev 4**

**Pairing (review each other's PRs, work together on the shared edge):**
- **Dev 3 ↔ Dev 4:** the core loop of the product. The AI review retrieves notes, and review decisions become notes. They build `notes.search` and "finding → note" together.
- **Dev 1 ↔ Dev 2:** engine/FFI ↔ desktop, plus the link contract.
- Dev 1 also reviews every AI write tool and every change to step completion (must-check acknowledgement, FR-019).

**AI agents.** GPT and Claude each pick up tasks inside one slice at a time, on that slice's branch. The slice owner reviews.

### 6.1 Day 1–2: remove the bottlenecks (Dev 1)
- ☐ X-1 Split `service.rs` into `service/core.rs` + `model.rs`, `pdf.rs`, `ai.rs`, `notes.rs`. Each module registers its own methods (`model.*`, `pdf.*`, `ai.*`, `notes.*`)
- ☐ X-2 Split `web/app.js` into `web/shell.js` (router, nav, API client) + `web/projects/`, `web/review/`, `web/ai/`, `web/notes/`
- ☐ X-3 `docs/api.md` for the core methods, checked by a test
- ☐ X-4 `CODEOWNERS` from the table above (needs the 4 GitHub usernames) + branch protection: CI green + 1 review
- ☐ X-5 CI job for the adapters with submodules, path-filtered (T-055)

### 6.2 Sprint 1 (2 weeks) – one walking skeleton per slice
Sprint goal: **each slice demos a thin feature end to end on the real share.**

**Dev 1 – Platform & Projects**
- ☐ X-1…X-5
- ☐ P-1 Real folder tree → `folder_layout.json` (model, PDF and output folders). Store tests on the real NAS (T-031)
- ☐ P-2 GitHub sign-in (T-072): user name in the history, per-user token for the AI
- ☐ P-3 Phases page: search/filter, auto-refresh. `ccs-server` as a Windows service
- ☐ P-4 Hook in `completeStep` for FR-019 (with Dev 4)
- **Demo:** sign in, find a phase, deep link, the history shows the real user

**Dev 2 – 3D Model**
- ☐ M-1 Finish the CCS Model shell (T-061, with GPT's work)
- ☐ M-2 `ccs-model` (T-051): STEP → assemblies/parts JSON, `model.summary` via `ccs_engine.dll` and the API
- ☐ M-3 3D view in WPF. Decide by the end of week 1 and record it as an ADR
- ☐ M-4 Links, desktop side (T-062)
- **Demo:** *Open model in CCS Model* on the web, the model opens, complete *3.a.ii.1*, and the web shows it done

**Dev 3 – Review & AI**
- ☐ R-1 `ccs-pdf` (T-052): pages, text, markups ↔ XFDF on the share
- ☐ R-2 Review page: PdfCraft viewer, manual markups
- ☐ R-3 `ccs-ai` spike (T-070, T-071): Copilot SDK + read-only tools (dev token until P-2)
- ☐ R-4 AI review worker (T-077) + first check (T-073): the `AI-prelim-sd` track reviews the Prelim SD against phase data (quantity, IDs, revision) → proposed markups → the checker accepts/rejects in SP-08 a3
- **Demo:** run the AI review on a real Prelim SD with a planted error. The AI finds it, it lands on the right page, the checker accepts it, and a colleague sees the markup

**Dev 4 – Notes & Quality**
- ☐ N-1 `ccs-notes` (T-090): note files + index, `notes.add/search/forStep/ack`
- ☐ N-2 Notes in step forms + must-check acknowledgement (T-091, with Dev 1's P-4)
- ☐ N-3 `notes.search` for the AI (T-093, with Dev 3)
- ☐ N-4 Seed ≥ 30 real notes (T-094). Build the eval set of outputs with known errors (T-074, with Dev 3)
- ☐ Q-1 Acceptance test sheet + release v0.2 (tags → zips, changelog)
- **Demo:** a must-check note blocks *3.b Record WPS* until it is ticked. The AI review cites the same note in a finding

### 6.3 Dependencies
```text
X-1/X-2 split files (Dev 1, day 1-2) ─▶ every slice works in its own files
P-2 sign-in ─▶ R-3 per-user Copilot (dev token until then)
N-1 notes ──┬─▶ N-2 notes at steps (+ P-4 hook) ─▶ must-check demo
            └─▶ N-3 notes.search ─▶ R-4 AI review cites notes
M-2 model.summary ─▶ R-4 (week 2: AI checks drawings vs model)
R-1 XFDF ─▶ R-4 proposed markups ─▶ "finding → note" (Dev 3 + Dev 4)
P-1 real folder tree ─▶ M-1, R-1, N-1
```

### 6.4 Working agreement
- Branch per task, named after the slice: `platform/p-2-sign-in`, `model/m-2`, `review/r-4-ai-check`, `notes/n-2-steps`. Small PRs. CI green + 1 review (pair partner, or the contract owner when a contract changes).
- **AI agents** (GPT, Claude) work on their own branch or worktree, never in a checkout someone else is using, and merge through PRs.
- **Stay in your slice's files.** To change a contract, open a small PR to its owner first.
- **No duplicate features across web and desktop** (D-9).
- **Use the notes ourselves.** Every bug found in review or by a user gets a note (`lesson` or `check`) in the same PR that fixes it.
- Every behaviour change updates sections 2–4 and adds one line under **Changelog › Unreleased**.
- 15-minute sync twice a week. Sprint demo every 2 weeks.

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
| D-13 | 2026-12-02 | AI review is a **parallel track** (SP-08) started by triggers in the process data, with gates only where an output leaves the team. Waiver with a reason when the review is not finished. The engine enforces AI-only and person-only steps | User direction. Work is never blocked by the AI (it may be slow, out of quota or offline), yet nothing is issued unreviewed without a recorded reason. Triggers and gates are data, so Dev 1/Dev 3 can tune them without code |
| D-12 | 2026-12-02 | Slices: Platform & Projects / 3D Model / **Review & AI** (one owner: AI is used to review outputs) / **Notes & Quality** (notes stored and retrieved at steps and by the AI). Notes are Markdown files on the share; must-check notes gate step completion | User direction. Review and AI are one feature loop. Notes turn single mistakes into permanent checks. Files on the share keep principle 4 (no DB). Supersedes the slice list in D-11; the slice principle of D-11 stays |
| D-11 | 2026-12-02 | Team split by **feature slice** (Platform & Projects / 3D Model / PDF Review / AI Copilot), each owned end to end; service and web split into per-slice modules | Removes the Dev 1 bottleneck and the shared hot files. One person can deliver a feature alone. Pairs 1↔4 and 2↔3 share real work, not just reviews. Supersedes D-7 |
| D-9 | 2026-12-02 | **Split app roles instead of parity**: web = project management + AI + PDF review; desktop (CCS Model, WPF) = 3D model work. Linked by shared phase data and deep links (FR-015). Supersedes the parity rule in the earlier team split and principle 1's "same features" reading | User decision. Each tool goes where it works best (browser for collaboration/review, desktop GPU app for 3D). Half the UI work |
| D-10 | 2026-12-02 | AI = **GitHub Copilot SDK** inside `ccs-server`, CCS data only through custom read/propose tools, built-in tools off, per-user GitHub sign-in | User choice (Copilot premium). The SDK provides the agent loop, streaming and tools and has a Rust crate. Per-user auth bills each user's premium requests and keeps an audit trail |
| D-8 | 2026-12-02 | SolidCraft (3D/STEP) and PdfCraft (PDF review/markup) as shallow submodules pinned to a commit. CCS reaches them only through adapter crates `ccs-model` / `ccs-pdf`. `ccs-engine` never links them | Both are Rust and MIT/Apache, so they fit the engine. Submodules keep the upstream link without copying ~900 MB. Adapters keep the core engine small and isolate upstream API churn. Fork into the org later if CCS needs changes |
| D-7 | 2026-12-02 | ~~Superseded by D-11.~~ Team split by architecture boundary (engine / web / desktop / process+QA) with single owners for the API and process contracts | Parallel work with few merge conflicts. Clear owner for every shared interface |

---

## 8. Changelog

### Unreleased
- [Model] Added an integrated title bar with quick save and edit history controls, menus, and a toggle for the right pane. Retained the model toolbar and unified WPF icon button sizing and interaction states.
- [Model] Converted the model window buttons to icons with tooltips and combined the orientation cube, compass ring and quarter-turn controls into one compact viewport control.
- [Model] Added freeform lasso selection with Window, Crossing and Fence modes, retained two-click rectangles, and added a compass ring and quarter-turn controls to the orientation cube.
- [Build] Repaired the root solution after an unresolved merge, restored the repo-relative desktop output, and removed accidentally tracked debug binaries.
- [Model] Fixed viewport input routing with a dedicated pointer surface. Added two-click selection windows, projected click fallback, animated ViewCube clicks, cube drag orbit and viewport icon menus. Removed the on-canvas Home button.
- [Model] Added Model Views and Visual Style controls at the upper left, with ViewCube at the upper right. The viewport supports click, window and crossing selection, Shift removal and Escape clear. STEP preview preserves object groups when provided by SolidCraft.
- [Build] Published the components into one `_Build/Installer` tree, renamed the auxiliary project desktop executable, and exposed project Web from CCS.Main.
- [Model] Added an interactive orientation cube with face, edge and corner navigation, six orthographic presets, eight isometric corners and a Home view.
- [Model] Split the C#/WPF model app into CCS.Main, CCS.Model, CCS.3D, CCS.Geometry and CCS.Viewport. The non-UI libraries target .NET without WPF.
- [Model] Renamed the WPF model project and executable to `CCS.Main`. Recreated the legacy dark model canvas with an adaptive grid, orientation triad, standard views and navigation.
- [Build] Added the root `CCS.sln` for Visual Studio with the Desktop model project, lifecycle desktop projects, and Web and Rust Engine solution items.
- [Build] Unified default Cargo, Visual Studio, standalone engine scripts and CI packaging output under the repository-root `_Build`.
- [Build] Added a repository-root Windows build that writes Web, Model3D, Engine and ProjectDesktop outputs and intermediates under `_Build`.
- [Platform] Separated the Web server into `web/server` with its own Cargo manifest and lockfile. Web, Desktop, and workflow Engine build independently.
- [Review] Added PdfCraft document structure inspection on the web project phase page, with a separate Windows build/install script. Desktop continues to use the bundled SolidCraft CLI for STEP model exchange.
- [Model] Edit part names, marks and materials, save a checksummed CCS document, and export a CSV part list from the active model.

### 2026-12-02 — v0.1.0 (consolidated baseline)
- Added a root version and aligned the WPF model workspace assembly version.
- Consolidated the project lifecycle platform and the native C#/WPF model workspace. The model workspace covers STEP review and exchange and read-only legacy CCS file inspection.
- Added the WPF model workspace to the Windows CI build. The SolidCraft and PdfCraft source builds and Windows acceptance are tracked separately.
- Legacy editing, IFC, 2D drawing production, BOM and the PdfCraft review workflow remain pending.
- [T-052] Desktop is the model workspace. It builds the pinned SolidCraft submodule for STEP exchange. PdfCraft is built separately for project drawing review, with platform integration pending.
- [T-051] Added a native C#/WPF model preview under `desktop/CCS.ModelPreview`. It opens STEP via the pinned SolidCraft CLI and inspects legacy CCS documents in read-only mode. Windows build and acceptance are pending.
- [T-076] AI review as a parallel track: new diagram **SP-08**, `review_triggers` (2.a.iii → prelim-sd, 2.d.iii → quoting, 3.c → production), `review_gates` (2.e, 4) with waiver reason, `ai` node type (AI worker only, enforced), `actor` and `reviewsOpen` in `getRun`, web UI states. New `ai` class in generated docs. Tests: AI track runs in parallel, actor rules, re-review loop, gate + waiver.
- [D-12] Review and AI merged into one slice (Dev 3: AI reviews outputs with PdfCraft markups). New slice **Notes & Quality** (Dev 4): notes stored on the share, shown at steps, must-check acknowledgement, `notes.search` for the AI. Spec: US-13 rewritten (AI output review), US-15 notes, FR-018/FR-019, risks R-11/R-12, phase 7 re-scoped, phase 9 notes, team split rewritten.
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
