<#
.SYNOPSIS
    Uninstall the RDP-Bridge Worker (DVC server) from the VM.
    Run this script INSIDE the RDP session on the VM.
.PARAMETER InstallDir
    Installation directory. Default: C:\RDP-Bridge
.PARAMETER WorkspaceDir
    Upload workspace created by install-worker.ps1. Default: <InstallDir>\Workspace
.PARAMETER ToolsDir
    Tools directory created by install-worker.ps1. Default: <InstallDir>\Tools
.PARAMETER RemoveData
    Also remove WorkspaceDir and ToolsDir. Default: false (data directories are preserved).
.EXAMPLE
    .\uninstall-worker.ps1
    .\uninstall-worker.ps1 -InstallDir D:\Tools\RDP-Bridge
    .\uninstall-worker.ps1 -RemoveData
#>
param(
    [string]$InstallDir   = "C:\RDP-Bridge",
    [string]$WorkspaceDir = "",
    [string]$ToolsDir     = "",
    [switch]$RemoveData
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
function Ok([string]$msg)   { Write-Host "    OK  $msg" -ForegroundColor Green }

# Servers are matched by path, so one installed elsewhere is never stopped.
function Get-InstalledServer {
    $root = [System.IO.Path]::GetFullPath($InstallDir).TrimEnd([char]92) + [char]92
    Get-Process rdp-simple-plugin-server-csharp -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase) }
}

if (-not $WorkspaceDir) { $WorkspaceDir = "$InstallDir\Workspace" }
if (-not $ToolsDir)     { $ToolsDir     = "$InstallDir\Tools" }

# --- Stop server -----------------------------------------------------------
Step "Stopping server"
$running = @(Get-InstalledServer)
$running | ForEach-Object { Stop-Process -Id $_.Id -Force }
if ($running.Count) { Ok "Stopped $($running.Count) process(es) running from $InstallDir" }
else { Ok "No server running from $InstallDir" }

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
    foreach ($dir in @($WorkspaceDir, $ToolsDir)) {
        # Refuse anything that is not a subdirectory - never recurse over a drive root.
        if ($dir.Length -le 3) { Write-Warning "Skipped (not a subdirectory): $dir"; continue }
        if (Test-Path $dir) {
            Remove-Item $dir -Recurse -Force
            Ok $dir
        }
    }
}

Write-Host ""
Write-Host "Worker uninstall complete." -ForegroundColor Green
