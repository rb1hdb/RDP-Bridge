<#
.SYNOPSIS
    Install the RDP-Bridge DVC client plugin on the host.
    Registers the COM LocalServer and adds it to the current user's startup.
.PARAMETER ClientExe
    Path to rdp-simple-plugin-client-csharp.exe (default: vm-share\client-trim\).
.PARAMETER InstallDir
    Directory where the client exe will be copied (default: %LOCALAPPDATA%\RDP-Bridge).
.PARAMETER Machine
    Register machine-wide (HKLM) instead of per-user (HKCU). Requires admin.
.EXAMPLE
    .\install-client.ps1
    .\install-client.ps1 -Machine
#>
param(
    [string]$ClientExe   = "",
    [string]$InstallDir  = "$env:LOCALAPPDATA\RDP-Bridge",
    [switch]$Machine
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent

if (-not $ClientExe) {
    $ClientExe = "$root\vm-share\client-trim\rdp-simple-plugin-client-csharp.exe"
}

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
function Ok([string]$msg)   { Write-Host "    OK  $msg" -ForegroundColor Green }
function Fail([string]$msg) { Write-Host "    ERR $msg" -ForegroundColor Red; exit 1 }

# --- Validate source -------------------------------------------------------
Step "Checking source binary"
if (-not (Test-Path $ClientExe)) {
    Fail "Client exe not found: $ClientExe`n    Run .\scripts\build.ps1 first."
}
Ok $ClientExe

# --- Copy to install dir ---------------------------------------------------
Step "Copying to install directory"
if (-not (Test-Path $InstallDir)) { New-Item -ItemType Directory -Force $InstallDir | Out-Null }
$dest = "$InstallDir\rdp-simple-plugin-client-csharp.exe"
Copy-Item $ClientExe $dest -Force
Ok $dest

# --- Register COM LocalServer ----------------------------------------------
Step "Registering COM LocalServer"
$regArgs = @("/register")
if ($Machine) { $regArgs += "/machine" }
& $dest @regArgs
if ($LASTEXITCODE -ne 0) { Fail "COM registration failed (exit $LASTEXITCODE)" }
Ok "COM registration complete"

# --- Add to startup --------------------------------------------------------
Step "Adding to startup"
$startupKey = if ($Machine) {
    "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run"
} else {
    "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run"
}
Set-ItemProperty -Path $startupKey -Name "RDPBridgeClient" -Value "`"$dest`""
Ok "Startup entry: RDPBridgeClient"

# --- Start now -------------------------------------------------------------
Step "Starting client plugin"
$running = Get-Process rdp-simple-plugin-client-csharp -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "    Already running (PID $($running.Id)) — skipping"
} else {
    Start-Process $dest -WindowStyle Hidden
    Start-Sleep -Milliseconds 500
    $running = Get-Process rdp-simple-plugin-client-csharp -ErrorAction SilentlyContinue
    if ($running) { Ok "Started (PID $($running.Id))" }
    else { Write-Warning "Process did not appear — check manually" }
}

Write-Host ""
Write-Host "Install complete." -ForegroundColor Green
Write-Host ""
Write-Host "Next steps:" -ForegroundColor White
Write-Host "  [HOST] 1. Open mstsc.exe and connect to the VM." -ForegroundColor White
Write-Host "            (mstsc loads the DVC client plugin automatically on connect)" -ForegroundColor DarkGray
Write-Host "  [VM]   2. Copy vm-share\server-trim\ to the VM (e.g. C:\RDPBridge\)" -ForegroundColor White
Write-Host "            via RDP clipboard or Explorer." -ForegroundColor DarkGray
Write-Host "            Contents: rdp-simple-plugin-server-csharp.exe  +  worker-config.json" -ForegroundColor DarkGray
Write-Host "  [VM]   3. (Optional) Edit worker-config.json inside the RDP session to" -ForegroundColor White
Write-Host "            set allowed_directories, working_directory, etc." -ForegroundColor DarkGray
Write-Host "            Without it, only C:\Windows\System32 tools are accessible." -ForegroundColor DarkGray
Write-Host "            Or edit config\worker-config.local.json here and re-run build.ps1." -ForegroundColor DarkGray
Write-Host "  [VM]   4. Start the server inside the RDP session:" -ForegroundColor White
Write-Host "            Start-Process 'C:\<vm-install-dir>\rdp-simple-plugin-server-csharp.exe'" -ForegroundColor Gray
Write-Host "            A new window opens — wait for: [SimpleServer] Channel opened successfully" -ForegroundColor DarkGray
Write-Host "  [HOST] 5. Open Claude Code in this directory." -ForegroundColor White
Write-Host "            The rdp_* MCP tools are now available (rdp_status, rdp_execute, etc.)" -ForegroundColor DarkGray
Write-Host ""
Write-Host "  To restart the channel later: .\scripts\restart.ps1 -VmInstallDir C:\<vm-install-dir>" -ForegroundColor DarkGray
