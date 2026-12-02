# CCS WPF migration preview

A native C#/WPF implementation of the STEP viewing and exchange workflow. The layout follows the uploaded CCS v0.1.86 workspace with a toolbar, center viewport, resizable Model Browser and Properties pane, and bottom command line. The preview contains no VB.NET, WinForms or CADability code.

## Windows x64 build

Use Windows with the .NET 8 SDK, Git, rustup, and Visual Studio Build Tools with MSVC and the Windows SDK. From `desktop/CCS.ModelPreview` in a CCS Git clone, run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Build_CCS.ps1
..\..\_Build\Model3D\CCS.Main.exe
```

The script initializes the pinned `third_party/solidcraft` submodule and builds the headless Rust CLI. The published app runs the bundled engine locally and does not require the SolidCraft GUI or a network connection. The build downloads dependencies. Keep the entire `_Build/Model3D` folder together for deployment. Visual Studio builds under `_Build/.intermediate/dotnet`. For STEP debugging, place the published `engine/solidcraft-cli.exe` next to the Debug executable in an `engine` subfolder.

## Model review

Open a STEP file. SolidCraft reads its geometry and generates a display OBJ for the WPF viewport. Drag with the left button to orbit, use the wheel to zoom, drag with the middle button to pan, and double-click the middle button to fit. The canvas view menu provides ISO, TOP, FRONT and RIGHT. GRID toggles the projected XY grid. Export STEP As reopens the staged original with SolidCraft and writes a STEP through the kernel. The OBJ serves only as the display mesh. Export is withheld if the engine reports diagnostics. The tool does not edit the original input.

## Migration status

Implemented in source: STEP open, 3D preview, basic model properties, camera controls, STEP re-export, progress status and cancellation.

Pending for parity with v0.1.86: editable CCS document persistence and legacy schema migration, native plate/profile/bolt/hole/weld modeling, selection and editing, native STEP reconstruction and IFC import, 2D drafting and sheets, sections, dimensions, BOM, DXF/PDF/SVG, templates, and the original automated tests. The current browser lists the model file and the properties summarize the preview mesh.

Windows build, execution and geometry comparison are pending. Validate with real single-part and multi-body files, review reported warnings, compare source and exported bodies and dimensions, then exercise cancel/retry and overwrite behavior.

## CCS document compatibility preview

Open CCS accepts the old plain JSON project files and the v0.1.86 SHA-256 envelope, including multiple models. Inspect models and parts in the browser. The viewport supports uncut rectangular plates and stored ImportedStep triangles; parts with other geometry are listed as having no preview. Save CCS Copy preserves the original bytes, including unsupported metadata. Editable persistence and schema upgrade are pending.
