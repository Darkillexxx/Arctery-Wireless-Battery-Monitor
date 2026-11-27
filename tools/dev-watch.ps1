# Arctery developer helper. While it runs (started by dev-watch.cmd, hidden), a file named deploy.request in the
# project folder rebuilds and reinstalls Arctery quietly: no windows, the settings window is not opened.
# The result goes to bin\deploy.log, the time it finished to bin\deploy.done.
# A file named dev-watch.stop in the project folder ends it.

$root = Split-Path -Parent $PSScriptRoot
$req  = Join-Path $root 'deploy.request'
$stop = Join-Path $root 'dev-watch.stop'

$created = $false
$mutex = New-Object System.Threading.Mutex($true, 'Arctery_DevWatch', [ref]$created)
if (-not $created) { exit }   # already running

Remove-Item $stop -Force -ErrorAction SilentlyContinue
while (-not (Test-Path $stop)) {
    if (Test-Path $req) {
        Remove-Item $req -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force (Join-Path $root 'bin') | Out-Null
        $log = Join-Path $root 'bin\deploy.log'
        # cmd writes the log itself: a pipe here would keep this script waiting for anything the installer starts
        & cmd.exe /c "`"$root\install.cmd`" quiet > `"$log`" 2>&1"
        Set-Content -Path (Join-Path $root 'bin\deploy.done') -Value ("{0} exit {1}" -f (Get-Date -Format s), $LASTEXITCODE)
    }
    Start-Sleep -Seconds 2
}
Remove-Item $stop -Force -ErrorAction SilentlyContinue
$mutex.ReleaseMutex()
