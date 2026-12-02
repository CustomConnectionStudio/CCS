$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$target = Join-Path $root '_Build'
$triple = 'x86_64-pc-windows-msvc'

function Invoke-Checked([string]$Command, [string[]]$CommandArgs) {
    & $Command @CommandArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Command failed with exit code $LASTEXITCODE." }
}

$repo = & git -C $root rev-parse --show-toplevel
if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $repo '.gitmodules'))) {
    throw 'Run this script from a Git clone of the CCS repository.'
}

Invoke-Checked git @('-C', $repo, 'submodule', 'update', '--init', '--recursive', '--depth', '1',
    '--', 'third_party/solidcraft', 'third_party/pdfcraft')

$packages = @(
    @{ Directory = 'solidcraft'; Name = 'solidcraft-cli' },
    @{ Directory = 'pdfcraft'; Name = 'pdfcraft-cli' }
)
$engine = Join-Path $target 'engine'
New-Item -Force -ItemType Directory $engine | Out-Null
foreach ($package in $packages) {
    $upstream = Join-Path $repo ('third_party/' + $package.Directory)
    $cargoTarget = Join-Path $upstream 'target'
    Push-Location $upstream
    try {
        Invoke-Checked cargo @('build', '--locked', '--release', '--target', $triple,
            '--target-dir', $cargoTarget, '-p', $package.Name, '--bin', $package.Name, '--no-default-features')
    } finally {
        Pop-Location
    }
    Copy-Item (Join-Path $cargoTarget "$triple/release/$($package.Name).exe") $engine -Force
    $noticeFolder = Join-Path $engine $package.Directory
    New-Item -Force -ItemType Directory $noticeFolder | Out-Null
    foreach ($notice in @('LICENSE-MIT', 'LICENSE-APACHE', 'LICENSE-BRAND', 'ATTRIBUTION.md', 'NOTICE')) {
        $source = Join-Path $upstream $notice
        if (Test-Path $source) { Copy-Item $source $noticeFolder -Force }
    }
}
Invoke-Checked dotnet @('publish', (Join-Path $root 'src/CCS.csproj'), '-c', 'Release',
    '-r', 'win-x64', '--self-contained', 'true', '-o', $target)
Write-Host ("Run " + (Join-Path $target 'CCS.exe'))
