<#
.SYNOPSIS
    Set up the RDP-Bridge Worker (DVC server) on the VM.
    Run this script INSIDE the RDP session on the VM.

    Copy the server binary to InstallDir before running this script,
    or pass -ServerExe to have the script copy it.

.PARAMETER InstallDir
    Directory where the server exe lives. Default: C:\RDP-Bridge
.PARAMETER ServerExe
    Optional path to the server binary to copy into InstallDir.
    Leave empty if the binary is already in place.
.PARAMETER WorkspaceDir
    Directory for uploads from the host. Default: <InstallDir>\Workspace
.PARAMETER ToolsDir
    Directory that contains the tools to expose. Default: <InstallDir>\Tools
.PARAMETER ConfigFile
    Path to a worker-config.json to copy into InstallDir.
    Leave empty to keep or generate config manually.
.EXAMPLE
    .\install-worker.ps1
    .\install-worker.ps1 -InstallDir C:\MyTools\Bridge -WorkspaceDir C:\MyTools\Workspace
#>
param(
    [string]$InstallDir   = "C:\RDP-Bridge",
    [string]$ServerExe    = "",
    [string]$WorkspaceDir = "",
    [string]$ToolsDir     = "",
    [string]$ConfigFile   = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
function Ok([string]$msg)   { Write-Host "    OK  $msg" -ForegroundColor Green }
function Fail([string]$msg) { Write-Host "    ERR $msg" -ForegroundColor Red; exit 1 }

# Servers are matched by path, so one installed elsewhere is never stopped or reported.
function Get-InstalledServer {
    $root = [System.IO.Path]::GetFullPath($InstallDir).TrimEnd([char]92) + [char]92
    Get-Process rdp-simple-plugin-server-csharp -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase) }
}

if (-not $WorkspaceDir) { $WorkspaceDir = "$InstallDir\Workspace" }
if (-not $ToolsDir)     { $ToolsDir     = "$InstallDir\Tools" }

# --- Validate session context ----------------------------------------------
Step "Checking session context"
$sessionId = [System.Diagnostics.Process]::GetCurrentProcess().SessionId
if ($sessionId -eq 0) { Fail "Session 0 detected - run this script inside the RDP session." }
Ok "Session ID: $sessionId"

# --- Create directories ----------------------------------------------------
Step "Creating directories"
foreach ($dir in @($InstallDir, $WorkspaceDir, $ToolsDir)) {
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
    Ok $dir
}

# --- Copy server binary (optional) -----------------------------------------
if ($ServerExe) {
    Step "Copying server binary"
    if (-not (Test-Path $ServerExe)) { Fail "Server exe not found: $ServerExe" }
    $destExe = "$InstallDir\rdp-simple-plugin-server-csharp.exe"
    Get-InstalledServer | ForEach-Object { Stop-Process -Id $_.Id -Force }
    Start-Sleep -Milliseconds 500   # let the OS release the file lock
    Copy-Item $ServerExe $destExe -Force
    Ok $destExe
}

# --- Copy configuration (optional) ----------------------------------------
if ($ConfigFile) {
    Step "Copying configuration"
    if (-not (Test-Path $ConfigFile)) { Fail "Config not found: $ConfigFile" }
    Copy-Item $ConfigFile "$InstallDir\worker-config.json" -Force
    Ok "$InstallDir\worker-config.json"
}

# --- Validate server exists -----------------------------------------------
$exe = "$InstallDir\rdp-simple-plugin-server-csharp.exe"
if (-not (Test-Path $exe)) {
    Write-Warning "Server exe not found at $exe"
    Write-Warning "Copy rdp-simple-plugin-server-csharp.exe to $InstallDir and run the server manually."
    exit 0
}

# --- Start server ----------------------------------------------------------
Step "Starting server"
Start-Process $exe -NoNewWindow
Start-Sleep -Seconds 2
$proc = Get-InstalledServer | Select-Object -First 1
if ($proc) { Ok "Running (PID $($proc.Id))" }
else { Write-Warning "Process did not appear - start manually: $exe" }

Write-Host ""
Write-Host "Worker setup complete." -ForegroundColor Green
Write-Host "  Verify on the host with: rdp_status()"
