# Tests, then builds dist\Stockmate (portable application) and dist\Stockmate-Setup.exe (installer).
#   powershell -ExecutionPolicy Bypass -File build.ps1 [-SkipTests]
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$dotnet = @("$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe", "$env:ProgramFiles\dotnet\dotnet.exe") |
    Where-Object { (Test-Path $_) -and ((& $_ --list-sdks) -match '^10\.') } | Select-Object -First 1
if (-not $dotnet) { throw 'SDK .NET 10 introuvable : https://dotnet.microsoft.com/download/dotnet/10.0' }
$env:DOTNET_ROOT = Split-Path $dotnet
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1
function Invoke-Checked { & $args[0] @($args | Select-Object -Skip 1); if ($LASTEXITCODE) { throw "Echec : $args" } }

if (-not $SkipTests) {
    Invoke-Checked $dotnet build tests\Stockmate.Tests -v q
    Invoke-Checked 'tests\Stockmate.Tests\bin\Debug\net10.0-windows\Stockmate.Tests.exe'
}
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
Invoke-Checked $dotnet publish src\Stockmate.UI -c Release -r win-x64 --self-contained -v q -o dist\Stockmate `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishReadyToRun=true -p:DebugType=none
Copy-Item docs\LICENCES.md, docs\UTILISATION.md dist\Stockmate

Invoke-Checked $dotnet restore installer\InnoSetup.csproj -v q
$cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$env:USERPROFILE\.nuget\packages" }
Invoke-Checked "$cache\tools.innosetup\6.7.3\tools\ISCC.exe" /Qp installer\Stockmate.iss
Get-ChildItem dist -Recurse -File | Select-Object @{n='Mo';e={[math]::Round($_.Length/1MB,1)}}, FullName | Format-Table -AutoSize
