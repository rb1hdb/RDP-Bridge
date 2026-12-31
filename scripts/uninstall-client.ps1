<#
.SYNOPSIS
    Uninstall the RDP-Bridge DVC client plugin from the host.
.PARAMETER InstallDir
    Directory where the client was installed (default: %LOCALAPPDATA%\RDP-Bridge).
.EXAMPLE
    .\uninstall-client.ps1
#>
param(
    [string]$InstallDir = "$env:LOCALAPPDATA\RDP-Bridge"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
function Ok([string]$msg)   { Write-Host "    OK  $msg" -ForegroundColor Green }

$exe = "$InstallDir\rdp-simple-plugin-client-csharp.exe"

# --- Stop running process --------------------------------------------------
Step "Stopping client plugin"
Get-Process rdp-simple-plugin-client-csharp -ErrorAction SilentlyContinue | Stop-Process -Force
Ok "Process stopped"

# --- Unregister COM --------------------------------------------------------
Step "Unregistering COM LocalServer"
if (Test-Path $exe) {
    & $exe /unregister
    if ($LASTEXITCODE -eq 0) { Ok "COM unregistration complete" }
    else { Write-Warning "Unregistration returned exit $LASTEXITCODE" }
} else {
    Write-Warning "Exe not found at $exe — skipping COM unregister"
}

# --- Remove startup entry --------------------------------------------------
Step "Removing startup entry"
foreach ($hive in @("HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                     "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run")) {
    $val = Get-ItemProperty -Path $hive -Name "RDPBridgeClient" -ErrorAction SilentlyContinue
    if ($val) {
        Remove-ItemProperty -Path $hive -Name "RDPBridgeClient"
        Ok "Removed from $hive"
    }
}

Write-Host ""
Write-Host "Uninstall complete." -ForegroundColor Green
