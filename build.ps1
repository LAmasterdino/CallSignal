param([string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $framework)) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (!(Test-Path $framework)) { throw '.NET Framework 4.x mit C#-Compiler wird benötigt.' }
$out = Join-Path $root "artifacts\$Configuration"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$icon = Join-Path $root 'CallSignal.ico'
$app = Join-Path $out 'CallSignal.exe'
$remove = Join-Path $out 'CallSignal-Deinstallieren.exe'
$setup = Join-Path $out 'CallSignal-Setup.exe'
$offline = Join-Path $out 'CallSignal-Setup-Offline.exe'
$version = Join-Path $root 'VersionInfo.cs'
function Invoke-CallSignalCompiler([string[]]$CompilerArguments) {
    & $framework @CompilerArguments
    if ($LASTEXITCODE -ne 0) { throw "C#-Compiler fehlgeschlagen ($LASTEXITCODE)." }
}
$common = @('/nologo','/target:winexe','/optimize+',"/win32icon:$icon",'/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll')
Invoke-CallSignalCompiler ($common + @('/reference:System.Web.Extensions.dll',"/out:$app",(Join-Path $root 'CallSignal.cs'),(Join-Path $root 'WebPages.cs'),(Join-Path $root 'SignalPreferences.cs'),(Join-Path $root 'NetworkAddresses.cs'),(Join-Path $root 'NetworkPeers.cs'),(Join-Path $root 'UpdateChecker.cs'),$version))
Invoke-CallSignalCompiler ($common + @('/define:UNINSTALLER',"/out:$remove",(Join-Path $root 'Installer.cs'),(Join-Path $root 'NetworkAddresses.cs'),(Join-Path $root 'FirewallRules.cs'),$version))
Invoke-CallSignalCompiler ($common + @("/resource:$app,CallSignalPayload","/resource:$remove,UninstallPayload","/out:$offline",(Join-Path $root 'Installer.cs'),(Join-Path $root 'NetworkAddresses.cs'),(Join-Path $root 'FirewallRules.cs'),$version))
Invoke-CallSignalCompiler ($common + @('/reference:System.Web.Extensions.dll',"/out:$setup",(Join-Path $root 'OnlineSetup.cs'),$version))
$hash = (Get-FileHash -Algorithm SHA256 $offline).Hash
[IO.File]::WriteAllText("$offline.sha256", "$hash  CallSignal-Setup-Offline.exe`r`n", [Text.Encoding]::ASCII)
Write-Host "Erstellt in $out"
