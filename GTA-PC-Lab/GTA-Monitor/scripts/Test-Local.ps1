$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$exe = Join-Path $root 'bin\GTA-Monitor.exe'
if (-not (Test-Path -LiteralPath $exe)) { & (Join-Path $PSScriptRoot 'Build.ps1') }
$test = Join-Path $root 'test-output'
New-Item -ItemType Directory -Path $test -Force | Out-Null
& $exe --self-test --data $test
if ($LASTEXITCODE -ne 0) { throw "Self-test failed ($LASTEXITCODE). Do not install the service." }
Write-Host 'Isolated synthetic test succeeded. No existing GTA, save, registry or security settings were modified.' -ForegroundColor Green
