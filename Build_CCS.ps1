param(
    [ValidateSet('All', 'Web', 'Model3D', 'Engine', 'ProjectDesktop')]
    [string]$Component = 'All'
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'CCS local packaging requires Windows x64.' }
$repo = $PSScriptRoot
$build = Join-Path $repo '_Build'
$intermediate = Join-Path $build '.intermediate'
$rustTarget = 'x86_64-pc-windows-msvc'
$engineTarget = Join-Path $intermediate 'engine'
$engineOutput = Join-Path $build 'Engine'

function Invoke-Checked([string]$Command, [string[]]$CommandArgs) {
    & $Command @CommandArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Command failed with exit code $LASTEXITCODE." }
}

if ($Component -in @('All', 'Engine', 'ProjectDesktop')) {
    Invoke-Checked cargo @('build', '--locked', '--release', '--manifest-path', (Join-Path $repo 'engine/Cargo.toml'),
        '--target', $rustTarget, '--target-dir', $engineTarget, '-p', 'ccs-ffi')
    New-Item -ItemType Directory -Force $engineOutput | Out-Null
    Copy-Item (Join-Path $engineTarget "$rustTarget/release/ccs_engine.dll") $engineOutput -Force
}

if ($Component -in @('All', 'Web')) {
    $webTarget = Join-Path $intermediate 'web'
    $webOutput = Join-Path $build 'Web'
    Invoke-Checked cargo @('build', '--locked', '--release', '--manifest-path', (Join-Path $repo 'web/server/Cargo.toml'),
        '--target', $rustTarget, '--target-dir', $webTarget)
    New-Item -ItemType Directory -Force $webOutput | Out-Null
    Copy-Item (Join-Path $webTarget "$rustTarget/release/ccs-server.exe") $webOutput -Force
    Copy-Item (Join-Path $repo 'web/deploy/README-web.txt') (Join-Path $webOutput 'README.txt') -Force
    $settings = Join-Path $webOutput 'ccs-server.json'
    if (-not (Test-Path -LiteralPath $settings)) {
        Copy-Item (Join-Path $repo 'web/deploy/ccs-server.example.json') $settings
    }
    & (Join-Path $repo 'tools/Build-PdfReview.ps1') -ServerDirectory $webOutput -CargoTargetDirectory (Join-Path $intermediate 'pdfcraft')
}

if ($Component -in @('All', 'Model3D')) {
    & (Join-Path $repo 'desktop/CCS.ModelPreview/Build_CCS.ps1') -OutputDirectory (Join-Path $build 'Model3D') `
        -CargoTargetDirectory (Join-Path $intermediate 'solidcraft') -DotnetArtifactsDirectory (Join-Path $intermediate 'model-dotnet')
}

if ($Component -in @('All', 'ProjectDesktop')) {
    $projectOutput = Join-Path $build 'ProjectDesktop'
    $projectArtifacts = Join-Path $intermediate 'project-dotnet'
    Invoke-Checked dotnet @('publish', (Join-Path $repo 'desktop/Ccs.Desktop'), '-c', 'Release',
        '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=false',
        "-p:ArtifactsPath=$projectArtifacts", '-o', $projectOutput)
    Copy-Item (Join-Path $engineOutput 'ccs_engine.dll') $projectOutput -Force
}

Write-Host "CCS build output: $build"
