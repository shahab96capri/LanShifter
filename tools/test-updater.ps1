# End-to-end test of LanShifter.Updater.exe on Windows, using the real package from tools/package.ps1.
#   1. A successful update: files replaced, the new version starts and confirms, backup kept, user data untouched.
#   2. A broken update (its LanShifter.exe exits at once): the updater restores the previous version.
# Usage: pwsh tools/test-updater.ps1   (after tools/package.ps1)
$ErrorActionPreference = "Stop"
$version = (Get-Content VERSION -Raw).Trim()
$root = Join-Path ([IO.Path]::GetTempPath()) ("lanshifter-e2e-" + [Guid]::NewGuid().ToString("N"))
$install = Join-Path $root "install"
$work = Join-Path $env:LOCALAPPDATA "LanShifter\Updates"
$appData = Join-Path $env:APPDATA "LanShifter"
New-Item -ItemType Directory -Force $install, $work, $appData | Out-Null

function Fail($message) { Write-Host "FAIL: $message"; Get-Content (Join-Path $work "updater.log") -ErrorAction SilentlyContinue | Write-Host; exit 1 }
function Stop-LanShifter { Get-Process LanShifter -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 500 }
function Result { $r = @{}; Get-Content (Join-Path $work "result.txt") | ForEach-Object { $k, $v = $_ -split '=', 2; $r[$k] = $v }; $r }
function Run-Update($staging) {
    Remove-Item (Join-Path $work "result.txt") -ErrorAction SilentlyContinue
    $app = Start-Process (Join-Path $install "LanShifter.exe") -PassThru
    Start-Sleep -Seconds 3
    $runner = Join-Path $root "runner"
    New-Item -ItemType Directory -Force $runner | Out-Null
    Copy-Item (Join-Path $install "LanShifter.Updater.exe*") $runner
    $updater = Start-Process (Join-Path $runner "LanShifter.Updater.exe") -PassThru -ArgumentList @(
        "--target", "`"$install`"", "--staging", "`"$staging`"", "--backup", "`"$(Join-Path $work 'backup')`"",
        "--work", "`"$work`"", "--pid", $app.Id, "--from", $version, "--to", $version)
    Start-Sleep -Seconds 1
    $app.CloseMainWindow() | Out-Null
    Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue   # LanShifter closes itself in real use
    if (-not $updater.WaitForExit(120000)) { Fail "the updater didn't finish" }
    return $updater.ExitCode
}

try {
    Stop-LanShifter
    Expand-Archive "out/LanShifter-v$version-win.zip" -DestinationPath $root
    Copy-Item (Join-Path $root "LanShifter\*") $install
    "portable=1" | Set-Content (Join-Path $install "settings.ini")
    "my notes" | Set-Content (Join-Path $install "notes.txt")
    $userSettings = Join-Path $appData "settings.ini"
    $hadSettings = Test-Path $userSettings
    if (-not $hadSettings) { "FirstRun=False`nKeyVisible=False" | Set-Content $userSettings }
    $settingsBefore = Get-FileHash $userSettings
    $exeBefore = (Get-FileHash (Join-Path $install "LanShifter.exe")).Hash

    # 1. A good update: the same build plus a new file.
    $good = Join-Path $root "good"
    Copy-Item (Join-Path $root "LanShifter") $good -Recurse
    "added by the update" | Set-Content (Join-Path $good "WHATS-NEW.txt")
    $code = Run-Update $good
    $r = Result
    if ($code -ne 0 -or $r.status -ne "ok") { Fail "good update: exit $code, status $($r.status), $($r.message)" }
    if (-not (Test-Path (Join-Path $install "WHATS-NEW.txt"))) { Fail "the new file wasn't installed" }
    if (-not (Test-Path (Join-Path $work "backup\backup-manifest.txt"))) { Fail "no backup was kept" }
    if ((Get-Content (Join-Path $install "settings.ini")) -ne "portable=1") { Fail "settings.ini next to the app was changed" }
    if ((Get-Content (Join-Path $install "notes.txt")) -ne "my notes") { Fail "a user file next to the app was changed" }
    if ((Get-FileHash $userSettings).Hash -ne $settingsBefore.Hash) { Fail "%APPDATA% settings were changed" }
    if (Get-ChildItem $install -Recurse -Include *.lsnew, *.lsold) { Fail "temporary files were left behind" }
    if (-not (Get-Process LanShifter -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$install*" })) { Fail "the new version isn't running" }
    Write-Host "PASS: update installed, restarted, backup kept, user data untouched"
    Stop-LanShifter

    # 2. A broken update: its LanShifter.exe exits immediately and never confirms it started.
    $broken = Join-Path $root "broken"
    Copy-Item (Join-Path $root "LanShifter") $broken -Recurse
    Copy-Item (Join-Path $env:SystemRoot "System32\whoami.exe") (Join-Path $broken "LanShifter.exe") -Force
    "from the broken update" | Set-Content (Join-Path $broken "BROKEN.txt")
    $code = Run-Update $broken
    # The restored LanShifter picks up (and clears) result.txt as it starts, so check the updater's log.
    $log = Get-Content (Join-Path $work "updater.log") -Raw
    if ($code -eq 0 -or $log -notmatch "Restored the previous version from the backup") { Fail "broken update wasn't rolled back (exit $code)" }
    if ((Get-FileHash (Join-Path $install "LanShifter.exe")).Hash -ne $exeBefore) { Fail "the previous LanShifter.exe wasn't restored" }
    if (Test-Path (Join-Path $install "BROKEN.txt")) { Fail "files added by the failed update were left behind" }
    if ((Get-Content (Join-Path $install "settings.ini")) -ne "portable=1") { Fail "settings.ini changed during rollback" }
    $restarted = $false
    for ($i = 0; $i -lt 20 -and -not $restarted; $i++) { Start-Sleep -Milliseconds 500; $restarted = [bool](Get-Process LanShifter -ErrorAction SilentlyContinue) }
    if (-not $restarted) { Fail "the previous version wasn't restarted" }
    Write-Host "PASS: failed update rolled back and the previous version restarted"
}
finally {
    Stop-LanShifter
    if (-not $hadSettings) { Remove-Item $userSettings -ErrorAction SilentlyContinue }
    Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue
}
