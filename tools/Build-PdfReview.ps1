param([string]$ServerDirectory, [string]$CargoTargetDirectory)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$target = 'x86_64-pc-windows-msvc'

& git -C $repo submodule update --init --recursive --depth 1 -- third_party/pdfcraft
if ($LASTEXITCODE -ne 0) { throw 'Could not initialize PdfCraft.' }

if (-not $CargoTargetDirectory) { $CargoTargetDirectory = Join-Path $repo '_Build/.intermediate/pdfcraft' }
Push-Location (Join-Path $repo 'third_party/pdfcraft')
try {
    & cargo build --locked --release --target-dir $CargoTargetDirectory --target $target -p pdfcraft-cli --bin pdfcraft-cli --no-default-features
    if ($LASTEXITCODE -ne 0) { throw 'PdfCraft CLI build failed.' }
} finally {
    Pop-Location
}

$cli = Join-Path $CargoTargetDirectory "$target/release/pdfcraft-cli.exe"
if ($ServerDirectory) {
    if (-not (Test-Path (Join-Path $ServerDirectory 'ccs-server.exe'))) {
        throw 'ServerDirectory must contain ccs-server.exe.'
    }
    Copy-Item $cli $ServerDirectory -Force
    $noticeFolder = Join-Path $ServerDirectory 'pdfcraft-notices'
    New-Item -ItemType Directory -Path $noticeFolder -Force | Out-Null
    foreach ($notice in @('LICENSE-MIT', 'LICENSE-APACHE', 'NOTICE', 'ATTRIBUTION.md')) {
        Copy-Item (Join-Path $repo ('third_party/pdfcraft/' + $notice)) $noticeFolder -Force
    }
}
Write-Host $cli
