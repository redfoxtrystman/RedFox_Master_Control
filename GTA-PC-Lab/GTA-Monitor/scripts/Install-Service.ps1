param([switch]$EnableVirtIO)
$ErrorActionPreference = 'Stop'
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($id)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run this explicit installation script in an administrator PowerShell.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$exe = Join-Path $root 'bin\GTA-Monitor.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Build and run Test-Local.ps1 successfully before installation.' }
if (Get-Service -Name 'GTA-Monitor' -ErrorAction SilentlyContinue) { throw 'GTA-Monitor already exists. This installer will not replace it.' }
$dest = Join-Path $env:ProgramFiles 'GTA-Monitor'
$data = Join-Path $env:ProgramData 'GTA-Monitor'
if ((Test-Path -LiteralPath $dest) -or (Test-Path -LiteralPath $data)) { throw 'An existing installation/data directory exists. Inspect it first; nothing overwritten.' }
$answer = Read-Host 'Install a LocalSystem background monitoring service? It will collect security metadata into ProgramData. Type INSTALL to confirm'
if ($answer -cne 'INSTALL') { Write-Host 'Cancelled.'; return }
New-Item -ItemType Directory -Path $dest,$data | Out-Null
Copy-Item -LiteralPath $exe -Destination (Join-Path $dest 'GTA-Monitor.exe')
# Restrict configuration and monitoring data to Administrators and SYSTEM.
& icacls.exe $data /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)(F)' '*S-1-5-32-544:(OI)(CI)(F)' | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Data ACL change failed; service not created.' }
$installed = Join-Path $dest 'GTA-Monitor.exe'
& $installed --init-config --data $data
if ($LASTEXITCODE -ne 0) { throw 'Initial configuration failed.' }
if ($EnableVirtIO) {
 $configPath = Join-Path $data 'config.json'
 $cfg = Get-Content -Raw -LiteralPath $configPath | ConvertFrom-Json
 $cfg.transport = 'virtio'
 $cfg | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $configPath -Encoding UTF8
}
New-Service -Name 'GTA-Monitor' -BinaryPathName ('"' + $installed + '" --service --data "' + $data + '"') -DisplayName 'GTA PC Lab Monitor' -Description 'Local-first GTA testing telemetry; no automatic security changes.' -StartupType Automatic | Out-Null
Start-Service -Name 'GTA-Monitor'
Get-Service -Name 'GTA-Monitor'
Write-Host "Data: $data. Dashboard requires administrator access to protected records."
