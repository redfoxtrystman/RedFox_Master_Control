Set-Location -LiteralPath $PSScriptRoot
$ErrorActionPreference='Stop'
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs=@('/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
& $csc /nologo @refs /out:Tests.exe Engine.cs Tests.cs
if($LASTEXITCODE){throw 'Test compile failed'}
& .\Tests.exe
if($LASTEXITCODE){throw 'Tests failed'}
& $csc /nologo /target:winexe /platform:x64 /optimize+ @refs /out:RedFox-ModDesk.exe Engine.cs Desktop.cs
if($LASTEXITCODE){throw 'UI build failed'}
$root=(Get-ChildItem -Directory -Filter 'test-*' | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$proc=Start-Process -FilePath .\RedFox-ModDesk.exe -ArgumentList @('--test-ui',('"' + $root + '"')) -WindowStyle Hidden -PassThru -Wait
if($proc.ExitCode){throw "UI check failed $($proc.ExitCode)"}
Write-Output "PASS dashboard binding + rendering"
