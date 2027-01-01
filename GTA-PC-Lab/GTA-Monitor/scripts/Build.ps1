# Build locally, offline, using Windows .NET Framework compiler.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Windows x64 .NET Framework compiler is missing. Install/repair .NET Framework 4.8 using an official Microsoft source.' }
$bin = Join-Path $root 'bin'
New-Item -ItemType Directory -Path $bin -Force | Out-Null
$files = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName)
$references = @('/reference:System.dll','/reference:System.Core.dll','/reference:System.Management.dll','/reference:System.ServiceProcess.dll','/reference:System.Xml.dll','/reference:System.Xml.Linq.dll','/reference:System.Web.Extensions.dll','/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll')
& $csc '/nologo' '/target:exe' '/platform:x64' '/optimize+' "/out:$bin\GTA-Monitor.exe" @references @files
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE). No installer has been run." }
Get-FileHash -Algorithm SHA256 -LiteralPath "$bin\GTA-Monitor.exe"
Write-Host "Build succeeded. Run the isolated self-test next; no service installed." -ForegroundColor Green
