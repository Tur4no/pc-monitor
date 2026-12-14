# Arma dist\PC-Monitor-Setup-<version>.exe y dist\PC-Monitor-portable-<version>.zip. Necesita Inno Setup.
# (Sin acentos a proposito, como empaquetar.ps1.)
$ErrorActionPreference = 'Stop'
$version = '0.1.1'
$dist = Join-Path $PSScriptRoot '..\dist'
# Carpeta limpia: la de dist\PC Monitor tiene tus datos y lo que hayas agregado, y eso no se reparte.
$limpia = Join-Path $dist 'instalador\PC Monitor'
if (Test-Path $limpia) { Remove-Item $limpia -Recurse -Force }
& (Join-Path $PSScriptRoot 'empaquetar.ps1') $limpia
$limpia = (Resolve-Path $limpia).Path
$dist = (Resolve-Path $dist).Path

$iscc = Get-Item "$env:LOCALAPPDATA\Programs\Inno Setup *\ISCC.exe", "${env:ProgramFiles}\Inno Setup *\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup *\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $iscc) { throw 'Falta Inno Setup: https://jrsoftware.org/isdl.php' }
& $iscc.FullName "/DOrigen=$limpia" "/DSalida=$dist" "/DVersion=$version" (Join-Path $PSScriptRoot 'instalador.iss')
if ($LASTEXITCODE -ne 0) { throw 'No se pudo armar el instalador.' }

Compress-Archive -Path $limpia -DestinationPath (Join-Path $dist "PC-Monitor-portable-$version.zip") -Force
Write-Output "Instalador y zip en: $dist"
