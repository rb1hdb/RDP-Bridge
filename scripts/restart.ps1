<#
.SYNOPSIS
    Restart the RDP-Bridge channel: kills the host client plugin, restarts it,
    then guides the operator through the VM and mstsc steps, and waits for the
    Named Pipe to confirm the channel is up.
.PARAMETER InstallDir
    Directory where the client exe is installed (default: %LOCALAPPDATA%\RDP-Bridge).
.PARAMETER TimeoutSeconds
    Seconds to wait for the Named Pipe before giving up (default: 90).
.PARAMETER VmInstallDir
    VM install directory shown in the action prompt (default: C:\RDPBridge).
.EXAMPLE
    .\restart.ps1
    .\restart.ps1 -VmInstallDir C:\AIRedTeam\RDP-Bridge
#>
param(
    [string]$InstallDir     = "$env:LOCALAPPDATA\RDP-Bridge",
    [int]   $TimeoutSeconds = 90,
    [string]$VmInstallDir   = "C:\RDPBridge"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
function Ok([string]$msg)   { Write-Host "    OK  $msg" -ForegroundColor Green }
function Info([string]$msg) { Write-Host "    ... $msg" -ForegroundColor DarkGray }
function Fail([string]$msg) { Write-Host "`n    ERR $msg" -ForegroundColor Red; exit 1 }

$exe  = "$InstallDir\rdp-simple-plugin-client-csharp.exe"
$pipe = "\\.\pipe\RDPBridge"

# --- 1. Kill old client plugin -----------------------------------------------
Step "Stopping client plugin"
$old = Get-Process rdp-simple-plugin-client-csharp -ErrorAction SilentlyContinue
if ($old) {
    $old | Stop-Process -Force
    Start-Sleep -Milliseconds 500
    Ok "Stopped (was PID $($old.Id))"
} else {
    Ok "Not running"
}

# --- 2. Validate installed binary --------------------------------------------
Step "Checking installed binary"
if (-not (Test-Path $exe)) {
    Fail "Client exe not found at $exe — run .\scripts\install-client.ps1 first."
}
Ok $exe

# --- 3. Start client plugin --------------------------------------------------
Step "Starting client plugin"
Start-Process $exe -WindowStyle Hidden
Start-Sleep -Milliseconds 800
$proc = Get-Process rdp-simple-plugin-client-csharp -ErrorAction SilentlyContinue
if (-not $proc) { Fail "Plugin process did not appear after start" }
Ok "Started (PID $($proc.Id))"

# --- 4. Guide operator -------------------------------------------------------
Write-Host ""
Write-Host ("=" * 60) -ForegroundColor DarkCyan
Write-Host "  ACTION REQUIRED — complete these steps now:" -ForegroundColor White
Write-Host ""
Write-Host "  [HOST] 1. Connect (or reconnect) mstsc.exe to the VM." -ForegroundColor White
Write-Host "            (This loads the client plugin into the new RDP session.)" -ForegroundColor DarkGray
Write-Host ""
Write-Host "  [VM]   2. Inside the RDP session, run:" -ForegroundColor White
Write-Host "       Stop-Process -Name rdp-simple-plugin-server-csharp ``" -ForegroundColor Gray
Write-Host "                    -Force -ErrorAction SilentlyContinue" -ForegroundColor Gray
Write-Host "       Start-Sleep 1" -ForegroundColor Gray
Write-Host "       Start-Process '$VmInstallDir\rdp-simple-plugin-server-csharp.exe' -NoNewWindow" -ForegroundColor Gray
Write-Host ""
Write-Host "  Expected server output: [SimpleServer] Channel opened successfully" -ForegroundColor DarkGray
Write-Host "  No further reconnect is needed after step 2." -ForegroundColor DarkGray
Write-Host ("=" * 60) -ForegroundColor DarkCyan
Write-Host ""

# --- 5. Wait for Named Pipe --------------------------------------------------
Step "Waiting for DVC channel (Named Pipe '$pipe')..."
$elapsed = 0
$interval = 2

while ($elapsed -lt $TimeoutSeconds) {
    $found = $false
    try {
        $client = [System.IO.Pipes.NamedPipeClientStream]::new('.', 'RDPBridge',
            [System.IO.Pipes.PipeDirection]::InOut,
            [System.IO.Pipes.PipeOptions]::None)
        $client.Connect(300)
        $client.Dispose()
        $found = $true
    } catch { }

    if ($found) {
        Ok "Named Pipe connected after ${elapsed}s — channel is up!"
        Write-Host ""
        Write-Host "  RDP-Bridge ready. Verify: rdp_status()" -ForegroundColor Green
        exit 0
    }
    Info "Elapsed: ${elapsed}s / ${TimeoutSeconds}s"
    Start-Sleep -Seconds $interval
    $elapsed += $interval
}

Write-Host ""
Write-Warning "Timed out after ${TimeoutSeconds}s — Named Pipe not detected."
Write-Warning "Check: mstsc.exe connected? VM server running and showing 'Channel opened'?"
exit 1
