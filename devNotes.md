# CCS – Development Notes

> Format: [GitHub Spec Kit](https://github.com/github/spec-kit) (constitution → spec → plan → tasks), kept in one file.
> **Every change to the repo adds an entry to the [Changelog](#8-changelog) and updates the affected sections.**

| | |
|---|---|
| Feature | `001-project-lifecycle` |
| Status | v0.1 – engine, web and WPF build green in CI. WPF UI not yet tried by a person on Windows (T-030) |
| Owner | Custom Connection Studio |
| Source process | `process/project_lifecycle_process.json` (diagrams in `docs/project_lifecycle.md`) |

---

## 1. Constitution

Non-negotiable principles. A change that breaks one needs an explicit amendment here first.

1. **One engine, many front-ends.** All workflow rules, validation, storage and diagrams live in the Rust engine (`engine/ccs-engine`). The web app and the WPF app call the same dispatcher (`Service::call`). Front-ends hold no business rules.
2. **The process is data.** The flow lives in `process/project_lifecycle_process.json`, step forms live in `process/step_forms.json`, and the folder tree lives in `process/folder_layout.json`. Docs are generated from the process data and never edited by hand (`ccs-docs --check` runs in CI).
3. **The project share is the database.** State is plain JSON inside each project/phase folder on the network drive. There is no separate DB server. A person can always see and back up everything with Explorer.
4. **Zero-install deployment.** Web = one `ccs-server.exe` (UI embedded, mermaid offline). Desktop = WPF folder with `ccs_engine.dll`. No Docker, Node, database or runtime install on user PCs (WPF publish is self-contained; diagrams use the WebView2 runtime that ships with Windows 10/11).
5. **Safe on a shared drive.** Every write is atomic and runs under a per-project lock file. Every save checks `rev`, so a stale client cannot overwrite a newer state.
6. **English only.** UI, messages, docs and code are in English.
7. **Test-first for rules.** Every flow rule in this spec has an automated acceptance test (`engine/ccs-engine/tests`). CI must be green before merge.

---

## 2. Specification

### 2.1 Summary
Steel-detailing teams run each project phase (ES-#) through four stages: **1 Intake → 2 Estimating → 3 Production → 4 Release**. CCS guides each phase step by step. It enforces the branches, waits and parallel work in the process diagrams, creates and uses the standard folder tree on the project share, and prevents duplicate assembly/part IDs at release.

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
- Desktop: run `CCS.exe` and pick the share on first start.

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
| *open* | Authentication on the LAN web server? | None yet. The user name is free text. See risk R-1. |

---

## 3. Plan

### 3.1 Technical context
| | |
|---|---|
| Engine | Rust 2021, crates `serde`, `serde_json`, `chrono`, `uuid`. Workspace `engine/` |
| Web | `ccs-server` (Rust, `tiny_http`, 8 worker threads). UI = plain HTML/JS in `web/`, embedded with `include_bytes!`. Mermaid 11 (`web/vendor/mermaid.min.js`, MIT) |
| Desktop | WPF .NET 8 (`net8.0-windows`), MVVM without frameworks, WebView2 for diagrams, P/Invoke to `ccs_engine.dll` |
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
| 2 Process is data | ✅ 3 JSON files. Docs check in CI |
| 3 Share is DB | ✅ `store.rs` |
| 4 Zero-install | ✅ single exe / self-contained WPF. ⚠️ WebView2 runtime is required for diagrams (preinstalled on Win 10/11; a fallback message is shown) |
| 5 Safe on share | ✅ lock + atomic + rev, tested |
| 6 English | ✅ |
| 7 Tests | ✅ engine/server/FFI. WPF UI has no automated UI tests (manual checklist T-030) |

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
  Ccs.Desktop/               WPF app (CCS.exe)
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
- ☐ T-051 Spike `ccs-model`: read a `.stp` with SolidCraft (library or `solidcraft-cli`), return assemblies/parts/bodies as JSON. Write a STEP back out → **Dev 1**
- ☐ T-052 Spike `ccs-pdf`: open a shop-drawing PDF with PdfCraft, list and add comments/markups, export and import XFDF → **Dev 3** (desktop UI), **Dev 2** (web viewer)
- ☐ T-053 Process: decide where STEP and PDF review sit in the flow (e.g. 2.b review of the Prelim SD, 3.a comments, 3.a.ii.1 model cross-check) and the folders/evidence they use → **Dev 4**
- ☐ T-054 Engine API: `modelSummary`, `pdfMarkups`, `addPdfMarkup` (via adapters), with tests → **Dev 1**
- ☐ T-055 CI job (path filter `third_party/**`, `engine/ccs-model/**`, `engine/ccs-pdf/**`): build the adapters with `submodules: true` → **Dev 4**

### Phase 6 – Polish / next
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

**Principle: split along the architecture.** Each person owns separate folders, so parallel work rarely conflicts. Only two contracts are shared, and each has one owner:
- **API contract** = method list + arguments + JSON shapes of `Service::call` (FR-011, `docs/api.md`). Owner: **Dev 1**.
- **Process contract** = `process/*.json` (flow, step forms, folder layout). Owner: **Dev 4**.

Anyone who needs a contract change opens a small PR (or issue) to the owner first, then builds against it.

| Role | Owns (folders) | Mission | Reviews PRs of |
|---|---|---|---|
| **Dev 1 – Engine** (Rust) | `engine/ccs-engine`, `engine/ccs-ffi`, `engine/ccs-docs`, `engine/ccs-model` (SolidCraft adapter) | Rules, storage on the share, API contract, performance | Dev 4 (process changes need engine tests) |
| **Dev 2 – Web** (Rust + JS) | `engine/ccs-server`, `web/`, `deploy/` | Web app for the office: auth, service mode, UI | Dev 3 (UI parity) |
| **Dev 3 – Desktop** (C#/WPF) | `desktop/`, `engine/ccs-pdf` (PdfCraft adapter) | WPF app: parity with web, installer, desktop-only extras | Dev 2 (UI parity) |
| **Dev 4 – Process, QA & Release** | `process/`, `docs/`, `devNotes.md`, `.github/` | Real folder tree and forms, acceptance tests with users, releases | Dev 1 (engine changes vs. the spec) |

Review pairs: **1 ↔ 4** (logic and spec) and **2 ↔ 3** (UI parity). Each pair learns the other's area, so nobody is a single point of failure.

### 6.1 Sprint 1 (2 weeks) – backlog per person

Days 1–2 unblock everyone: Dev 1 publishes the API doc, and Dev 4 brings the real folder tree.

**Dev 1 – Engine**
- ☐ E-1 (day 1) Write `docs/api.md`: every method, args, response and error kind, with JSON examples. Generated or checked by a test so it cannot go stale.
- ☐ E-2 Apply the real `folder_layout.json` from P-1. Run the store tests against the real SMB share/NAS: lock, rename, stale lock (T-031, R-2).
- ☐ E-3 `lifecycle.json` schema migration (`schema` field): load v1 and upgrade on write. Test with fixture files.
- ☐ E-4 Large-share performance: benchmark `listRuns` on 1,000 phases, add an optional index file if > 2 s (T-041).
- ☐ E-5 New methods requested by Dev 2/3 (e.g. `undoLastStep` for admins, `addNote`), added to `METHODS` + tests + api.md.
- ☐ E-6 (week 2) SolidCraft spike T-051 → `ccs-model` adapter crate.

**Dev 2 – Web**
- ☐ W-1 Office-mode authentication (T-040, R-1). Decide between (a) IIS/ARR reverse proxy with Windows auth passing the user name and (b) a users file. Record the decision as an ADR, then implement. The user name comes from auth, not the free-text box.
- ☐ W-2 Run `ccs-server.exe` as a Windows service (`--install-service` / `--uninstall-service`) + a deploy guide.
- ☐ W-3 UI: search/filter phases (PRJ, ES, stage, TBD), auto-refresh every 30 s, keyboard-friendly forms.
- ☐ W-4 Playwright end-to-end test in CI (create → OEM track → release), with Dev 4's scenarios.

**Dev 3 – Desktop**
- ☐ D-1 (day 1) ~~Get the WPF publish green in CI~~ (done). Run checklist T-030 on Windows and log the bugs.
- ☐ D-2 Parity with W-3: search/filter, auto-refresh (poll `listRuns` or a `FileSystemWatcher` on `_ccs`).
- ☐ D-3 Desktop extras: drag files onto a step to copy them into its evidence folder; open/preview evidence files.
- ☐ D-4 Packaging and update (T-042): signed zip or MSIX, version shown in the app, "new version available" check on the share.
- ☐ D-5 (week 2) PdfCraft spike T-052: review/markup a shop drawing from the step's evidence folder.

**Dev 4 – Process, QA & Release**
- ☐ P-1 (day 1) Collect the real folder tree of the share (`tree /d`) and the naming rules. Update `process/folder_layout.json` and the evidence folders/extensions.
- ☐ P-2 Review every step form with the detailers: which fields are required, field names, extra steps. Update `process/step_forms.json` and `docs` (`ccs-docs`).
- ☐ P-3 Write the acceptance scenarios (Given/When/Then, section 2.2) as a test sheet. Run them with 2–3 real users on the web exe against a copy of the share.
- ☐ P-4 Releases: tag `v0.1.x` → CI publishes `CCS-Web.zip` / `CCS-Desktop.zip`. Changelog, deploy notes, 1-page user guide.
- ☐ P-5 (week 2) T-053: where 3D model and PDF review fit in the process. Bring 2–3 real `.stp` and shop-drawing PDFs as test fixtures.

### 6.2 Dependencies
```text
E-1 api.md ─────────────┬─▶ W-1/W-3 (web) ─┐
                        └─▶ D-2/D-3 (wpf) ─┤
P-1 real folder tree ─▶ E-2 real share ────┼─▶ P-3 user acceptance ─▶ P-4 release v0.2
P-2 forms review ──────────────────────────┘
W-3 ⇄ D-2 (same features, ship together for parity)
E-5 new methods ◀── requests from W-x / D-x
```

### 6.3 Working agreement
- Branch per task: `e-2-real-share`, `w-1-auth`, `d-1-ci-green`, `p-1-folder-layout`. Small PRs into `main`. CI must be green, plus 1 review from the pair partner.
- A PR that changes behaviour updates sections 2–4 of this file and adds one line under **Changelog › Unreleased**, tagged with its task id, e.g. `- [W-3] Phase search and filter`. This file is append-only, so merges stay trivial.
- Only Dev 1 edits `METHODS` / `service.rs`, and only Dev 4 edits `process/*.json`. Others request changes.
- Web and desktop features that users see ship in the same release (parity).
- 15-minute sync twice a week, focused on contract changes and blockers.

---

## 7. Decisions (ADR log)
| # | Date | Decision | Why |
|---|---|---|---|
| D-1 | 2026-12-02 | Rust engine shared via HTTP (web) and C ABI (WPF) | One rule set. Single-file deploy. User choice |
| D-2 | 2026-12-02 | JSON files on the share instead of a DB server | User requirement: project data = folder tree on the network drive. Nothing to install |
| D-3 | 2026-12-02 | Generic `Service::call(method, args)` instead of per-endpoint REST | Web and desktop cannot drift. One place to add a method |
| D-4 | 2026-12-02 | Mermaid rendered client-side (browser / WebView2) from engine-generated text | Same diagrams as the docs. No graph layout code to maintain |
| D-5 | 2026-12-02 | Optimistic `rev` check + per-project lock file | Works on SMB without a server. Prevents lost updates |
| D-6 | 2026-12-02 | Node.js prototype removed | Superseded by the Rust engine (D-1). Its tests were ported 1:1 |
| D-8 | 2026-12-02 | SolidCraft (3D/STEP) and PdfCraft (PDF review/markup) as shallow submodules pinned to a commit. CCS reaches them only through adapter crates `ccs-model` / `ccs-pdf`. `ccs-engine` never links them | Both are Rust and MIT/Apache, so they fit the engine. Submodules keep the upstream link without copying ~900 MB. Adapters keep the core engine small and isolate upstream API churn. Fork into the org later if CCS needs changes |
| D-7 | 2026-12-02 | Team split by architecture boundary (engine / web / desktop / process+QA) with single owners for the API and process contracts | Parallel work with few merge conflicts. Clear owner for every shared interface |

---

## 8. Changelog

### Unreleased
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
