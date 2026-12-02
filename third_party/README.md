# Third-party engines

Pinned as shallow git submodules. CCS never edits these folders directly. Changes go upstream, or into a fork under `CustomConnectionStudio` (see devNotes D-8).

| Folder | Upstream | Role in CCS | Licence |
|---|---|---|---|
| `solidcraft/` | [tangency-labs/solidcraft](https://github.com/tangency-labs/solidcraft) | 3D model engine: read/write STEP (`.stp`/`.step`), model data for cross-checks (step 3.a.ii.1) | MIT OR Apache-2.0. **Brand:** the SolidCraft name, logo and icons are under `LICENSE-BRAND` and may not be used as a mark in CCS. Say "uses SolidCraft" in text, not as product branding |
| `pdfcraft/` | [storytold/pdfcraft](https://github.com/storytold/pdfcraft) | PDF review & markup: comments/annotations, XFDF, measure, compare, redact (shop drawings, cover pages) | MIT OR Apache-2.0 |

## Use

```bash
git clone --recurse-submodules --shallow-submodules https://github.com/CustomConnectionStudio/CCS
# or, in an existing clone:
git submodule update --init --depth 1
```

CI does not fetch these folders unless a job asks for them (`submodules: true` in `actions/checkout`). This keeps normal CI runs fast; SolidCraft alone is about 840 MB.

## Update a pin

```bash
cd third_party/pdfcraft
git fetch --depth 1 origin main && git checkout FETCH_HEAD
cd ../.. && git add third_party/pdfcraft
git commit -m "Bump pdfcraft to <sha>"
```

Record every bump in `devNotes.md › Changelog` with the old and new commit.

Toolchains: SolidCraft pins Rust **1.99.1** (`solidcraft/rust-toolchain.toml`). Build it from its own folder so its toolchain file applies.

## Application boundaries

The C#/WPF Desktop workspace works with models and builds only SolidCraft. PdfCraft belongs to the drawing review workflow in the project platform. Run `tools/Build-PdfReview.ps1` on Windows to build its CLI separately for review integration. Use `tools/Build-PdfReview.ps1 -ServerDirectory <folder-containing-ccs-server.exe>` to build and install it for the web server. On a project phase page, select a drawing under **PDF drawing inspection**. The server returns a document structure report and discards the temporary upload. The upload limit is 16 MiB. Markup and revision comparison remain pending.
