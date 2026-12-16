<#
.SYNOPSIS
    Install the RDP-Bridge Worker (DVC server) on the VM.
    Run this script INSIDE the RDP session on the VM.

    The script copies the server binary and configuration from the host's
    redirected drive (\\tsclient\V\) to C:\AIRedTeam\RDP-Bridge\.

.PARAMETER ServerExe
    Path to the server binary. Default: \\tsclient\V\server-trim\rdp-simple-plugin-server-csharp.exe
.PARAMETER InstallDir
    Installation directory on the VM. Default: C:\AIRedTeam\RDP-Bridge
.PARAMETER ConfigSource
    Path to the worker-config.json to deploy. Default: \\tsclient\V\worker-config.json
.EXAMPLE
    .\install-worker.ps1
    .\install-worker.ps1 -InstallDir C:\RDPBridge
#>
param(
    [string]$ServerExe    = "\\tsclient\V\server-trim\rdp-simple-plugin-server-csharp.exe",
    [string]$InstallDir   = "C:\AIRedTeam\RDP-Bridge",
    [string]$ConfigSource = "\\tsclient\V\worker-config.json"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
function Ok([string]$msg)   { Write-Host "    OK  $msg" -ForegroundColor Green }
function Fail([string]$msg) { Write-Host "    ERR $msg" -ForegroundColor Red; exit 1 }

# --- Validate we are inside an RDP session ---------------------------------
Step "Checking session context"
$sessionId = [System.Diagnostics.Process]::GetCurrentProcess().SessionId
if ($sessionId -eq 0) { Fail "Session 0 detected — run this script inside the RDP session, not as a service." }
Ok "Session ID: $sessionId"

# --- Create directories ----------------------------------------------------
Step "Creating directories"
foreach ($dir in @($InstallDir, "C:\AIRedTeam\Workspace", "C:\AIRedTeam\Tools\ivy-skills")) {
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
    Ok $dir
}

# --- Copy server binary ----------------------------------------------------
Step "Copying server binary"
if (-not (Test-Path $ServerExe)) {
    Fail "Server exe not found: $ServerExe`n    Ensure the host's V: drive is redirected (drivestoredirect:s:V: in Default.rdp)."
}
$destExe = "$InstallDir\rdp-simple-plugin-server-csharp.exe"
# Stop server if running before overwriting
Get-Process rdp-simple-plugin-server-csharp -ErrorAction SilentlyContinue | Stop-Process -Force
Copy-Item $ServerExe $destExe -Force
Ok $destExe

# --- Copy configuration ----------------------------------------------------
Step "Copying configuration"
$destConfig = "$InstallDir\worker-config.json"
if (Test-Path $ConfigSource) {
    Copy-Item $ConfigSource $destConfig -Force
    Ok $destConfig
} elseif (-not (Test-Path $destConfig)) {
    Write-Warning "Config not found at $ConfigSource and no existing config — server will use built-in defaults."
} else {
    Write-Host "    Keeping existing $destConfig"
}

# --- Start server ----------------------------------------------------------
Step "Starting server"
Start-Process $destExe -NoNewWindow
Start-Sleep -Seconds 2
$proc = Get-Process rdp-simple-plugin-server-csharp -ErrorAction SilentlyContinue
if ($proc) { Ok "Running (PID $($proc.Id))" }
else { Write-Warning "Process did not appear — start manually: $destExe" }

Write-Host ""
Write-Host "Worker install complete." -ForegroundColor Green
Write-Host "  Verify on the host with: rdp_status()"
