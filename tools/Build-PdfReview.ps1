$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$target = 'x86_64-pc-windows-msvc'

& git -C $repo submodule update --init --recursive --depth 1 -- third_party/pdfcraft
if ($LASTEXITCODE -ne 0) { throw 'Could not initialize PdfCraft.' }

Push-Location (Join-Path $repo 'third_party/pdfcraft')
try {
    & cargo build --locked --release --target $target -p pdfcraft-cli --bin pdfcraft-cli --no-default-features
    if ($LASTEXITCODE -ne 0) { throw 'PdfCraft CLI build failed.' }
} finally {
    Pop-Location
}
