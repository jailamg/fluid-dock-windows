# Publishes the version in FluidDock.csproj for everyone: the app looks at the releases of its own repository. Push first: GitHub puts the tag on what is there.
#   .\tools\release.ps1 -Notes "What is new, for the user"
# It signs the version with the key of signing-key.ps1. Raise <Version> in src\FluidDock\FluidDock.csproj first. A dock running from dist is left alone. -Try builds and checks, and publishes nothing.
param([Parameter(Mandatory)][string]$Notes, [switch]$Try)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. "$PSScriptRoot\signing-key.ps1"
$updater = Get-Content "$root\src\FluidDock\Updater.cs" -Raw
if (-not $updater.Contains("Maker = `"$(Get-PublicKey)`"")) { throw 'The key on this PC is not the one the app knows. Every app out there would refuse this version.' }
$repo = [regex]::Match((Get-Content "$root\src\FluidDock\Updater.cs" -Raw), 'Repo = "([^"]+)"').Groups[1].Value
$version = [regex]::Match((Get-Content "$root\src\FluidDock\FluidDock.csproj" -Raw), '<Version>(\d+\.\d+\.\d+)</Version>').Groups[1].Value
if (-not $repo -or -not $version) { throw 'No repository in Updater.cs, or no version like 1.2.3 in FluidDock.csproj.' }

$to = "$root\dist\release"
& "$root\publish.ps1" -To $to
if ($LASTEXITCODE) { throw 'The build failed.' }
$exe = "$to\FluidDock.exe"
Remove-Item "$to\FluidDock-old.exe" -ErrorAction SilentlyContinue
if ((Get-Item $exe).VersionInfo.ProductVersion -ne $version) { throw "The exe is not version $version." }

# Nothing of this PC may be in a public file: neither the name of its user nor where the project is.
$target = [regex]::Match((Get-Content "$root\src\FluidDock\FluidDock.csproj" -Raw), "<TargetFramework>([^<]+)<").Groups[1].Value
$found = Get-ChildItem "$root\src\FluidDock\obj\Release\$target" -Recurse -Filter FluidDock.dll
if (-not $found) { throw 'There is no program to look through.' }
foreach ($file in $found) {
    $text = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($file.FullName)).Replace([string][char]0, '') # without zeros, both kinds of text read the same
    if ($text.IndexOf($repo, [StringComparison]::Ordinal) -lt 0) { throw "The look through $($file.FullName) does not work." }
    foreach ($word in $env:USERNAME, $root) { if ($text.IndexOf($word, [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw "$($file.FullName) contains $word." } }
}

$sum = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$json = [ordered]@{ version = $version; sha256 = $sum; notes = $Notes } | ConvertTo-Json
[IO.File]::WriteAllText("$to\latest.json", $json, (New-Object Text.UTF8Encoding($false)))
$signer = Get-Signer
$signature = $signer.SignData([IO.File]::ReadAllBytes("$to\latest.json"), [Security.Cryptography.HashAlgorithmName]::SHA256)
[IO.File]::WriteAllText("$to\latest.json.sig", [Convert]::ToBase64String($signature))
[IO.File]::WriteAllText("$to\notes.txt", $Notes, (New-Object Text.UTF8Encoding($false)))
Write-Host "Fluid Dock $version, sha256 $sum"
if ($Try) { Write-Host 'Nothing was published.'; exit 0 }
gh release create "v$version" $exe "$to\latest.json" "$to\latest.json.sig" --repo $repo --title "Fluid Dock $version" --notes-file "$to\notes.txt"
if ($LASTEXITCODE) { throw 'GitHub did not take the release.' }
