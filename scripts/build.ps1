<#
.SYNOPSIS
    Build all RDP-Bridge components and stage VM binaries.
.PARAMETER Configuration
    Build configuration: Release (default) or Debug.
.EXAMPLE
    .\build.ps1
    .\build.ps1 -Configuration Debug
#>
param(
    [string]$Configuration = "Release"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }
function Ok([string]$msg)   { Write-Host "    OK  $msg" -ForegroundColor Green }
function Fail([string]$msg) { Write-Host "    ERR $msg" -ForegroundColor Red; exit 1 }

# --- Prerequisites -------------------------------------------------------
Step "Checking prerequisites"
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) { Fail ".NET SDK not found. Install from https://dotnet.microsoft.com" }
$ver = (dotnet --version)
if ($ver -notmatch "^8\.") { Write-Warning "Expected .NET 8, found $ver - continuing anyway" }
Ok ".NET $ver"

# --- Stop MCP server if running (it locks the DLL during rebuild) --------
$mcpProc = Get-Process rdp-bridge-mcp -ErrorAction SilentlyContinue
if ($mcpProc) {
    Step "Stopping MCP Server (holds DLL lock during rebuild)"
    $mcpProc | Stop-Process -Force
    Start-Sleep -Milliseconds 500
    Ok "Stopped (PID $($mcpProc.Id)) - if the rdp_* tools do not come back, restart your MCP client"
}

# --- MCP Server (host) ---------------------------------------------------
Step "Building MCP Server"
dotnet build "$root\src\rdp-bridge-mcp\rdp-bridge-mcp.csproj" -c $Configuration --nologo -v q
if ($LASTEXITCODE -ne 0) { Fail "MCP Server build failed" }
Ok "src\rdp-bridge-mcp"

# --- DVC Server (VM, single-file) ----------------------------------------
Step "Publishing DVC Server for VM"
dotnet publish "$root\rdp-dvc-plugin-samples\Simple\dotnet\rdp-simple-plugin-server\rdp-simple-plugin-server.csproj" `
    -c $Configuration -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o "$root\vm-share\server-trim" --nologo -v q
if ($LASTEXITCODE -ne 0) { Fail "DVC Server publish failed" }
Ok "vm-share\server-trim\rdp-simple-plugin-server-csharp.exe"

# --- DVC Client Plugin (host, single-file) --------------------------------
Step "Publishing DVC Client Plugin"
dotnet publish "$root\rdp-dvc-plugin-samples\Simple\dotnet\rdp-simple-plugin-client\rdp-simple-plugin-client.csproj" `
    -c $Configuration -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o "$root\vm-share\client-trim" --nologo -v q
if ($LASTEXITCODE -ne 0) { Fail "DVC Client publish failed" }
Ok "vm-share\client-trim\rdp-simple-plugin-client-csharp.exe"

# --- Stage worker config (local override if present) ---------------------
$localConfig  = "$root\config\worker-config.local.json"
$stagedConfig = "$root\vm-share\server-trim\worker-config.json"
if (Test-Path $localConfig) {
    Copy-Item $localConfig $stagedConfig -Force
    Ok "vm-share\server-trim\worker-config.json  (staged from config\worker-config.local.json)"
} else {
    Write-Host "    --  No config\worker-config.local.json found - server will use built-in defaults" -ForegroundColor DarkGray
    Write-Host "        Copy config\worker.example.json to config\worker-config.local.json and edit it." -ForegroundColor DarkGray
}

# --- Summary -------------------------------------------------------------
Write-Host ""
Write-Host "Build complete ($Configuration)" -ForegroundColor Green
Write-Host ""
Write-Host "  Host:  vm-share\client-trim\rdp-simple-plugin-client-csharp.exe"
Write-Host "  VM:    vm-share\server-trim\rdp-simple-plugin-server-csharp.exe"
if (Test-Path $stagedConfig) {
Write-Host "  Conf:  vm-share\server-trim\worker-config.json"
}
Write-Host "  MCP:   src\rdp-bridge-mcp\bin\$Configuration\net8.0\"
Write-Host ""
Write-Host "Next steps:"
Write-Host "  [HOST] .\scripts\install-client.ps1   (follow the prompts for VM steps)"
