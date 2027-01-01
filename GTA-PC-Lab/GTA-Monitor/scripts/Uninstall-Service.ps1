$ErrorActionPreference = 'Stop'
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run as administrator.' }
if ((Read-Host 'Stop and unregister GTA-Monitor? All program files, database and evidence will remain. Type UNINSTALL') -cne 'UNINSTALL') { return }
$svc = Get-Service -Name 'GTA-Monitor' -ErrorAction SilentlyContinue
if ($svc) { Stop-Service -Name 'GTA-Monitor' -ErrorAction Stop; & sc.exe delete GTA-Monitor; if ($LASTEXITCODE -ne 0) { throw 'Service deletion failed.' } }
Write-Host 'Service unregistered. Evidence and configuration retained; no game files touched.'
