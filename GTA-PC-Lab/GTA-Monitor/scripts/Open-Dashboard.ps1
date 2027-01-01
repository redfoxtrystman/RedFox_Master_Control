param([string]$DataDir = (Join-Path $env:ProgramData 'GTA-Monitor'))
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$exe = Join-Path $root 'bin\GTA-Monitor.exe'
if (-not (Test-Path -LiteralPath $exe)) { $exe = Join-Path $env:ProgramFiles 'GTA-Monitor\GTA-Monitor.exe' }
if (-not (Test-Path -LiteralPath $exe)) { throw 'Build the app first.' }
& $exe --dashboard --data $DataDir
