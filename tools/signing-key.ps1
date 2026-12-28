# The key that signs new versions. The app takes only a version signed with it, so whoever gets into the GitHub account still cannot send one out.
#   .\tools\signing-key.ps1 -New              makes the key, once, and shows its public half for Updater.cs
#   .\tools\signing-key.ps1 -Backup E:\       writes a copy that works on another PC: keep it off this PC, and show it to nobody
#   .\tools\signing-key.ps1 -Restore E:\fluid-dock-key.txt
# The key lies in the user's folder, never in the project, locked by Windows to this user on this PC.
param([switch]$New, [string]$Backup, [string]$Restore)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$keyFile = "$env:USERPROFILE\.fluid-dock\update-key"

function Save-Key([byte[]]$key) {
    if ($key.Length -ne 96) { throw 'This is not a key of Fluid Dock.' }
    if (Test-Path $keyFile) { throw "There is a key already, in $keyFile. Without it no app out there takes an update, so it is never replaced." }
    New-Item -ItemType Directory -Force (Split-Path $keyFile) | Out-Null
    [IO.File]::WriteAllBytes($keyFile, [Security.Cryptography.ProtectedData]::Protect($key, $null, 'CurrentUser'))
}
function Read-Key {
    if (-not (Test-Path $keyFile)) { throw "There is no key on this PC. Restore it from its copy: tools\signing-key.ps1 -Restore <file>" }
    , [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyFile), $null, 'CurrentUser')
}
function Get-Signer {
    $key = Read-Key
    $p = New-Object Security.Cryptography.ECParameters
    $p.Curve = [Security.Cryptography.ECCurve+NamedCurves]::nistP256
    $q = New-Object Security.Cryptography.ECPoint
    $q.X = [byte[]]$key[32..63]; $q.Y = [byte[]]$key[64..95]
    $p.Q = $q; $p.D = [byte[]]$key[0..31]
    [Security.Cryptography.ECDsa]::Create($p)
}
function Get-PublicKey { $key = Read-Key; [Convert]::ToBase64String([byte[]]$key[32..95]) }

if ($New) {
    $made = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
    $p = $made.ExportParameters($true)
    Save-Key ([byte[]]($p.D + $p.Q.X + $p.Q.Y))
    Write-Host "Made a key in $keyFile"
    Write-Host "Public half: $(Get-PublicKey)"
}
if ($Restore) { Save-Key ([Convert]::FromBase64String((Get-Content $Restore | Where-Object { $_ -and $_ -notlike '#*' }))); Write-Host "Restored. Public half: $(Get-PublicKey)" }
if ($Backup) {
    $to = if (Test-Path $Backup -PathType Container) { Join-Path $Backup 'fluid-dock-key.txt' } else { $Backup }
    if (Test-Path $to) { throw "$to is there already." }
    [IO.File]::WriteAllLines($to, [string[]]('# Secret: signs the updates of Fluid Dock. Whoever has it can make an update that the app takes.', '# To use it on another PC: tools\signing-key.ps1 -Restore <this file>', [Convert]::ToBase64String((Read-Key))))
    Write-Host "Copied to $to. Keep it away from this PC and from the internet."
}
