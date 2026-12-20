# Builds the release package from Release builds of LanShifter and its updater:
#   out/LanShifter-v<VERSION>-win.zip          LanShifter/ folder with everything needed to run
#   out/LanShifter-v<VERSION>-win.zip.sha256   "<sha256>  LanShifter-v<VERSION>-win.zip"
# Usage (from the repository root, after `dotnet build -c Release`):  pwsh tools/package.ps1
param([string]$Configuration = "Release", [string]$Out = "out")
$ErrorActionPreference = "Stop"

$version = (Get-Content VERSION -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "VERSION must be MAJOR.MINOR.PATCH, found '$version'." }

$app = "src/LanShifter/bin/$Configuration/net48"
$updater = "src/LanShifter.Updater/bin/$Configuration/net48"
$stage = Join-Path $Out "LanShifter"
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force $stage | Out-Null

Copy-Item "$app/LanShifter.exe", "$app/LanShifter.exe.config", "$updater/LanShifter.Updater.exe", "$updater/LanShifter.Updater.exe.config", "README.md" $stage

# The version stamped on the exes must be the one in VERSION (and so the tag).
foreach ($exe in "LanShifter.exe", "LanShifter.Updater.exe") {
    $stamped = (Get-Item (Join-Path $stage $exe)).VersionInfo.ProductVersion
    if ($stamped -ne $version) { throw "$exe is version $stamped but VERSION says $version." }
}

$name = "LanShifter-v$version-win.zip"
$zip = Join-Path $Out $name
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path $stage -DestinationPath $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path (Resolve-Path $Out) "$name.sha256"), "$hash  $name`n")
Write-Host "Packaged $name ($hash)"
if ($env:GITHUB_OUTPUT) {
    "zip=$zip", "name=$name", "version=$version" | Out-File -Append -Encoding utf8 $env:GITHUB_OUTPUT
}
