# CCS – Project Life Cycle

Guides every steel-detailing project phase through **Intake → Estimating → Production → Release**, following the process diagrams in [`docs/project_lifecycle.md`](docs/project_lifecycle.md). Project data lives in the project folders on the network drive.

| Part | What | Deploy |
|---|---|---|
| **Engine** (`engine/`) | Rust: workflow rules, storage on the share, diagrams | inside the two apps |
| **CCS Web** | Project management, AI copilot (GitHub Copilot), PDF review & markup. `ccs-server.exe` with the UI embedded | unzip `CCS-Web.zip`, set the share in `ccs-server.json`, double-click |
| **CCS Model** (desktop) | 3D model work (STEP via SolidCraft). WPF + `ccs_engine.dll` | unzip `CCS-Desktop.zip`, run `CCS.Model.exe`, pick the share |

| **3D model** (`third_party/solidcraft`) | [SolidCraft](https://github.com/tangency-labs/solidcraft): reads/writes STEP | submodule, used through `ccs-model` (planned) |
| **PDF review** (`third_party/pdfcraft`) | [PdfCraft](https://github.com/storytold/pdfcraft): annotations, markup, compare | submodule, used through `ccs-pdf` (planned) |

No Docker, Node, database or .NET install is needed. Clone with `--recurse-submodules --shallow-submodules` to get the two engines (see [`third_party/README.md`](third_party/README.md)). Download both zips from the CI run or a GitHub Release.

## How it works
- Each phase is a folder: `<share>/<PRJ-#>/<ES-#>/`. Creating a phase creates the standard sub-folders (`process/folder_layout.json`).
- Phase state is `<phase>/_ccs/lifecycle.json`. Released assembly/part IDs are in `<project>/_ccs/id-registry.json`.
- The flow, the step forms and the folder tree are JSON in `process/`. Change them without touching code.
- Web and desktop are **two linked apps with different jobs**, not two copies of one app. They share the engine and the phase data. *Open model in CCS Model* (web) and *Open in web* (desktop) jump to the same phase.

## Run the web app
```text
ccs-server.exe                                   uses ccs-server.json next to the exe
ccs-server.exe --root \\fileserver\Projects      this PC only (http://127.0.0.1:8080)
ccs-server.exe --root P:\Projects --host 0.0.0.0 whole office (http://<pc-name>:8080)
```

## Develop
See [`devNotes.md`](devNotes.md): spec, plan, tasks, decisions, changelog, and the commands to build and test.

## Build projects separately

| Project | Entry point | Build |
|---|---|---|
| Web | `web/server/Cargo.toml` embeds the UI from `web/` | `cargo build --locked --release --manifest-path web/server/Cargo.toml` |
| Desktop model workspace | `desktop/CCS.ModelPreview/src/CCS.Main.csproj` | On Windows, run `desktop/CCS.ModelPreview/Build_CCS.ps1` to package SolidCraft with the WPF app. |
| Shared workflow engine | `engine/Cargo.toml` | `cargo build --locked --workspace --manifest-path engine/Cargo.toml` |

For Web drawing inspection on Windows, install the pinned PdfCraft CLI beside the Web server with `tools/Build-PdfReview.ps1`. The platform desktop shell remains buildable via `desktop/CCS.Desktop.sln`.

## Build on Windows into `_Build`

From the repository root, run `powershell -ExecutionPolicy Bypass -File .\Build_CCS.ps1`.
Install Git, the .NET 8 SDK, rustup, and Visual Studio Build Tools with MSVC x64 and the Windows SDK on the build machine.

| Output | Contents |
|---|---|
| `_Build/Web/` | `ccs-server.exe`, PdfCraft, and server settings. Edit `ccs-server.json` to set the project share. |
| `_Build/Model3D/` | `CCS.Main.exe` and `engine/solidcraft-cli.exe`. |
| `_Build/Engine/` | `ccs_engine.dll`. |
| `_Build/ProjectDesktop/` | WPF project-management client and its engine DLL. |
| `_Build/.intermediate/` | Cargo and .NET intermediate build files. |

Use `-Component Web`, `Model3D`, `Engine` or `ProjectDesktop` to build one component. Rebuilding Web preserves any existing `_Build/Web/ccs-server.json`.

Visual Studio and direct .NET builds use `_Build/.intermediate/dotnet`. Direct Cargo builds launched from the repository use `_Build/.intermediate/cargo`. The standalone model build script publishes to `_Build/Model3D` by default, and the PdfCraft script stores its Cargo output in `_Build/.intermediate/pdfcraft`.

## Open CCS in Visual Studio

Open `CCS.sln` from the repository root to see the Desktop 3D project, project-management Desktop, C# engine wrapper, and wrapper tests in **Solution Explorer**. The **Web** and **Engine (Rust)** folders expose their Cargo manifests and source entry points as solution items. Build Rust with Cargo or with `Build_CCS.ps1`.

For WPF model debugging, select **CCS.Main** as the startup project. To build and package both external engines, use the root build script.

### Desktop model projects

| Project | Responsibility |
|---|---|
| `CCS.Main` | WPF startup and user workflows. |
| `CCS.Model` | CCS documents, part metadata, persistence and CSV part lists. |
| `CCS.Cad` | SolidCraft process integration and STEP/OBJ preview exchange. |
| `CCS.Geometry` | Shared point and mesh data without a WPF dependency. |
| `CCS.Viewport` | WPF CAD canvas, grid and mesh rendering adapter. |
