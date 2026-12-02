param(
    [string]$OutputDirectory,
    [string]$CargoTargetDirectory,
    [string]$DotnetArtifactsDirectory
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
$target = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $repo '_Build/Model3D' }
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
if ($DotnetArtifactsDirectory) { $publishArgs += "-p:ArtifactsPath=$DotnetArtifactsDirectory" }
Invoke-Checked dotnet $publishArgs
$engine = Join-Path $target 'engine'
New-Item -Force -ItemType Directory $engine | Out-Null
Copy-Item (Join-Path $CargoTargetDirectory "$triple\release\solidcraft-cli.exe") $engine -Force
foreach ($notice in @('LICENSE-MIT', 'LICENSE-APACHE', 'LICENSE-BRAND', 'ATTRIBUTION.md')) {
    $source = Join-Path $upstream $notice
    if (Test-Path $source) { Copy-Item $source $engine -Force }
}
Write-Host ("Run " + (Join-Path $target 'CCS.Main.exe'))
