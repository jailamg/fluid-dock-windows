# Builds the single exe into dist, and keeps the version it replaces as FluidDock-old.exe.
# The exe must never be renamed or replaced while it runs: it still reads parts of itself from that path,
# for example when the tray menu first opens, and would crash.
param([string]$To = "$PSScriptRoot\dist")
$ErrorActionPreference = 'Stop'
$new = Join-Path ([IO.Path]::GetTempPath()) "FluidDock-publish"
dotnet publish "$PSScriptRoot\src\FluidDock" -c Release -o $new -v q
if ($LASTEXITCODE -ne 0) { exit 1 }

New-Item -ItemType Directory -Force $To | Out-Null
$To = (Resolve-Path $To).Path
if (Get-Process FluidDock* | Where-Object { $_.Path -like "$To\*" }) {
    Write-Host "Fluid Dock is running from $To. Nothing was replaced: choose Exit from the tray icon, then run this again."
    exit 2
}
$exe = Join-Path $To 'FluidDock.exe'
if (Test-Path $exe) { Move-Item $exe (Join-Path $To 'FluidDock-old.exe') -Force }
Copy-Item "$new\FluidDock.exe" $exe
Write-Host "Published $((Get-Item $exe).VersionInfo.ProductVersion) to $exe"
