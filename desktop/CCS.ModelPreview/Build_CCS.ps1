$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$commit = '6d4810c50677641b61888c401b9945178e18b5c4'
$upstream = Join-Path $root 'tools\solidcraft'
$target = Join-Path $root '_Build'
$triple = 'x86_64-pc-windows-msvc'

function Invoke-Checked([string]$Command, [string[]]$CommandArgs) {
    & $Command @CommandArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Command failed with exit code $LASTEXITCODE." }
}

if (-not (Test-Path (Join-Path $upstream '.git'))) {
    Invoke-Checked git @('init', $upstream)
    Invoke-Checked git @('-C', $upstream, 'remote', 'add', 'origin', 'https://github.com/tangency-labs/solidcraft.git')
}
Invoke-Checked git @('-C', $upstream, 'fetch', '--depth', '1', 'origin', $commit)
Invoke-Checked git @('-C', $upstream, 'checkout', '--detach', $commit)
Invoke-Checked git @('-C', $upstream, 'submodule', 'update', '--init', '--recursive', '--depth', '1')

Push-Location $upstream
try {
    Invoke-Checked cargo @('build', '--locked', '--release', '--target', $triple, '-p', 'solidcraft-cli', '--bin', 'solidcraft-cli', '--no-default-features')
} finally {
    Pop-Location
}
Invoke-Checked dotnet @('publish', (Join-Path $root 'src\CCS.csproj'), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', $target)
$engine = Join-Path $target 'engine'
New-Item -Force -ItemType Directory $engine | Out-Null
Copy-Item (Join-Path $upstream "target\$triple\release\solidcraft-cli.exe") $engine -Force
foreach ($notice in @('LICENSE-MIT', 'LICENSE-APACHE', 'LICENSE-BRAND', 'ATTRIBUTION.md')) {
    $source = Join-Path $upstream $notice
    if (Test-Path $source) { Copy-Item $source $engine -Force }
}
Write-Host ("Run " + (Join-Path $target 'CCS.exe'))
