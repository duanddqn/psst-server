# build.ps1 — Build psst-server for a target platform
# Usage:
#   .\build.ps1              # builds all targets
#   .\build.ps1 -Target pi   # builds for Raspberry Pi 64-bit (linux-arm64)
#   .\build.ps1 -Target pi32 # builds for Raspberry Pi 32-bit (linux-arm)
#   .\build.ps1 -Target linux # builds for x64 Linux
#   .\build.ps1 -Target win  # builds for Windows x64

param(
    [ValidateSet("all", "pi", "pi32", "linux", "win")]
    [string]$Target = "all"
)

$proj = "$PSScriptRoot\..\src\PsstServer.csproj"
$out  = "$PSScriptRoot\..\dist"

New-Item -ItemType Directory -Path $out -Force | Out-Null

function Build([string]$rid, [string]$name) {
    Write-Host "Building $name ($rid)..." -ForegroundColor Cyan
    dotnet publish $proj -r $rid --self-contained true /p:PublishAot=false -c Release -o "$out\$rid" 2>&1
    if ($LASTEXITCODE -ne 0) { Write-Error "Build failed for $rid"; exit 1 }

    $tar = "$out\psst-server-$name.tar.gz"
    tar -czf $tar -C "$out\$rid" .
    Write-Host "  -> $tar" -ForegroundColor Green
}

switch ($Target) {
    "pi"    { Build "linux-arm64" "arm64" }
    "pi32"  { Build "linux-arm"   "arm32" }
    "linux" { Build "linux-x64"   "linux-x64" }
    "win"   { Build "win-x64"     "win-x64" }
    "all"   {
        Build "linux-arm64" "arm64"
        Build "linux-arm"   "arm32"
        Build "linux-x64"   "linux-x64"
        Build "win-x64"     "win-x64"
    }
}

Write-Host "Done." -ForegroundColor Green
