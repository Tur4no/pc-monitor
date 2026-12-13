# Arma la carpeta instalable en ..\dist\PC Monitor: PcMonitor.exe, Instrumentos, Skins, Textos, Datos y bin\ con todo lo demas.
# Compilar antes la APK (gradlew assembleRelease). Se puede repetir: no borra Datos ni los archivos que agregaste.
# (Sin acentos a proposito: Windows PowerShell 5.1 lee mal un script UTF-8 sin BOM.)
param([string]$destino)
$ErrorActionPreference = 'Stop'
if (-not $destino) { $destino = Join-Path $PSScriptRoot '..\dist\PC Monitor' }
$bin = Join-Path $destino 'bin'
New-Item -ItemType Directory -Force $bin, (Join-Path $destino 'Datos') | Out-Null
$destino = (Resolve-Path $destino).Path
$bin = Join-Path $destino 'bin'

dotnet publish (Join-Path $PSScriptRoot 'src\PcMonitor.App') -c Release -r win-x64 --self-contained true -o $bin "-p:ExeEn=$destino" -v q
if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar.' }

foreach ($carpeta in 'Instrumentos', 'Skins', 'Textos') {
    $origen = Join-Path $bin $carpeta
    New-Item -ItemType Directory -Force (Join-Path $destino $carpeta) | Out-Null
    Copy-Item (Join-Path $origen '*') (Join-Path $destino $carpeta) -Force
    Remove-Item $origen -Recurse -Force
}
# El exe de bin y los simbolos de depuracion no hacen falta.
Remove-Item (Join-Path $bin 'PcMonitor.App.exe'), (Join-Path $bin '*.pdb') -Force
Write-Output "Listo: $destino"
