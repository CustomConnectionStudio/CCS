param(
    [string]$OutputDirectory,
    [string]$CargoTargetDirectory
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$triple = 'x86_64-pc-windows-msvc'

function Invoke-Checked([string]$Command, [string[]]$CommandArgs) {
    & $Command @CommandArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Command failed with exit code $LASTEXITCODE." }
}

$repo = & git -C $root rev-parse --show-toplevel
if ($LASTEXITCODE -ne 0) { throw 'Run this script from a Git clone of CCS.' }
$target = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $repo '_Build/Installer' }
Invoke-Checked git @('-C', $repo, 'submodule', 'update', '--init', '--recursive', '--depth', '1', '--', 'third_party/solidcraft')
$upstream = Join-Path $repo 'third_party/solidcraft'

if (-not $CargoTargetDirectory) { $CargoTargetDirectory = Join-Path $repo '_Build/.intermediate/solidcraft' }
Push-Location $upstream
try {
    Invoke-Checked cargo @('build', '--locked', '--release', '--target', $triple, '--target-dir', $CargoTargetDirectory, '-p', 'solidcraft-cli', '--bin', 'solidcraft-cli', '--no-default-features')
} finally {
    Pop-Location
}
$publishArgs = @('publish', (Join-Path $root 'src\CCS.Main.csproj'), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', $target)
Invoke-Checked dotnet $publishArgs
Copy-Item (Join-Path $CargoTargetDirectory "$triple\release\solidcraft-cli.exe") $target -Force
$notices = Join-Path $target 'solidcraft-notices'
New-Item -Force -ItemType Directory $notices | Out-Null
foreach ($notice in @('LICENSE-MIT', 'LICENSE-APACHE', 'LICENSE-BRAND', 'ATTRIBUTION.md')) {
    $source = Join-Path $upstream $notice
    if (Test-Path $source) { Copy-Item $source $notices -Force }
}
Write-Host ("Run " + (Join-Path $target 'CCS.Main.exe'))
