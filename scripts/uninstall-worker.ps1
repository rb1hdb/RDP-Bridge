<#
.SYNOPSIS
    Uninstall the RDP-Bridge Worker (DVC server) from the VM.
    Run this script INSIDE the RDP session on the VM.
.PARAMETER InstallDir
    Installation directory. Default: C:\AIRedTeam\RDP-Bridge
.PARAMETER RemoveData
    Also remove C:\AIRedTeam\Workspace and C:\AIRedTeam\Tools\ivy-skills.
    Default: false (data directories are preserved).
.EXAMPLE
    .\uninstall-worker.ps1
    .\uninstall-worker.ps1 -RemoveData
#>
param(
    [string]$InstallDir  = "C:\AIRedTeam\RDP-Bridge",
    [switch]$RemoveData
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
function Ok([string]$msg)   { Write-Host "    OK  $msg" -ForegroundColor Green }

# --- Stop server -----------------------------------------------------------
Step "Stopping server"
Get-Process rdp-simple-plugin-server-csharp -ErrorAction SilentlyContinue | Stop-Process -Force
Ok "Process stopped"

# --- Remove install directory ----------------------------------------------
Step "Removing install directory"
if (Test-Path $InstallDir) {
    Remove-Item $InstallDir -Recurse -Force
    Ok $InstallDir
} else {
    Write-Host "    Not found: $InstallDir"
}

# --- Remove data directories (optional) -----------------------------------
if ($RemoveData) {
    Step "Removing data directories"
    foreach ($dir in @("C:\AIRedTeam\Workspace", "C:\AIRedTeam\Tools\ivy-skills")) {
        if (Test-Path $dir) {
            Remove-Item $dir -Recurse -Force
            Ok $dir
        }
    }
}

Write-Host ""
Write-Host "Worker uninstall complete." -ForegroundColor Green
