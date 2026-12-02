param(
    [ValidateSet('All', 'Web', 'Model3D', 'Engine', 'ProjectDesktop')]
    [string]$Component = 'All'
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'CCS local packaging requires Windows x64.' }
$repo = $PSScriptRoot
$build = Join-Path $repo '_Build'
$installer = Join-Path $build 'Installer'
$intermediate = Join-Path $build '.intermediate'
$staging = Join-Path $intermediate ('publish-' + [guid]::NewGuid().ToString('N'))
$files = Join-Path $staging 'files'
$rustTarget = 'x86_64-pc-windows-msvc'
$engineTarget = Join-Path $intermediate 'engine'

function Invoke-Checked([string]$Command, [string[]]$CommandArgs) {
    & $Command @CommandArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Command failed with exit code $LASTEXITCODE." }
}

function Merge-PublishTree([string]$Source, [string]$Destination) {
    foreach ($file in Get-ChildItem -LiteralPath $Source -File -Recurse) {
        if ($file.Extension -eq '.pdb') { continue }
        $relative = $file.FullName.Substring($Source.Length + 1)
        $target = Join-Path $Destination $relative
        if (Test-Path -LiteralPath $target) {
            if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
                throw "Build output collision: $relative"
            }
            continue
        }
        New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
}

try {
    New-Item -ItemType Directory -Path $files -Force | Out-Null
    if ($Component -in @('All', 'Engine', 'ProjectDesktop')) {
        Invoke-Checked cargo @('build', '--locked', '--release', '--manifest-path', (Join-Path $repo 'engine/Cargo.toml'),
            '--target', $rustTarget, '--target-dir', $engineTarget, '-p', 'ccs-ffi')
        Copy-Item (Join-Path $engineTarget "$rustTarget/release/ccs_engine.dll") $files
    }

    if ($Component -in @('All', 'Web')) {
        $webTarget = Join-Path $intermediate 'web'
        Invoke-Checked cargo @('build', '--locked', '--release', '--manifest-path', (Join-Path $repo 'web/server/Cargo.toml'),
            '--target', $rustTarget, '--target-dir', $webTarget)
        Copy-Item (Join-Path $webTarget "$rustTarget/release/ccs-server.exe") $files
        Copy-Item (Join-Path $repo 'web/deploy/README-web.txt') (Join-Path $files 'README-Web.txt')
        Copy-Item (Join-Path $repo 'web/deploy/ccs-server.example.json') (Join-Path $files 'ccs-server.example.json')
        & (Join-Path $repo 'tools/Build-PdfReview.ps1') -ServerDirectory $files -CargoTargetDirectory (Join-Path $intermediate 'pdfcraft')
    }

    if ($Component -in @('All', 'Model3D')) {
        $modelPublish = Join-Path $staging 'model'
        & (Join-Path $repo 'desktop/CCS.ModelPreview/Build_CCS.ps1') -OutputDirectory $modelPublish `
            -CargoTargetDirectory (Join-Path $intermediate 'solidcraft')
        Merge-PublishTree $modelPublish $files
    }

    if ($Component -in @('All', 'ProjectDesktop')) {
        $projectPublish = Join-Path $staging 'project'
        $engineDll = Join-Path $files 'ccs_engine.dll'
        Invoke-Checked dotnet @('publish', (Join-Path $repo 'desktop/Ccs.Desktop'), '-c', 'Release',
            '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=false', "-p:CcsEngineDll=$engineDll", '-o', $projectPublish)
        Merge-PublishTree $projectPublish $files
    }

    New-Item -ItemType Directory -Path $installer -Force | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath $files) {
        Copy-Item -LiteralPath $item.FullName -Destination $installer -Recurse -Force
    }
    if ($Component -in @('All', 'Web')) {
        $settings = Join-Path $installer 'ccs-server.json'
        if (-not (Test-Path -LiteralPath $settings)) {
            $previous = Join-Path $build 'Web/ccs-server.json'
            $source = if (Test-Path -LiteralPath $previous) { $previous } else { Join-Path $installer 'ccs-server.example.json' }
            Copy-Item -LiteralPath $source -Destination $settings
        }
    }
    Write-Host "CCS installer source: $installer"
} finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
