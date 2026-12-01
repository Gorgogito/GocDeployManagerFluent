<#
.SYNOPSIS
    Genera el paquete de distribucion de GocDeployManager (ZIP autocontenido + instalador por usuario).
.DESCRIPTION
    Publica la aplicacion con el runtime de .NET incluido (los PCs destino no necesitan instalar nada),
    agrega los scripts de instalacion y comprime todo en artifacts\GocDeployManager-<version>.zip.
.EXAMPLE
    .\installer\publish.ps1
#>
param(
    [string]$Configuracion = 'Release',
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'

$raiz = Split-Path -Parent $PSScriptRoot
$proyecto = Join-Path $raiz 'src\GocDeployManager.UI\GocDeployManager.UI.csproj'

[xml]$xml = Get-Content $proyecto
$version = $xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { $version = '1.0.0' }

$nombre = "GocDeployManager-$version"
$salida = Join-Path $raiz "artifacts\$nombre"
$zip = Join-Path $raiz "artifacts\$nombre.zip"

if (Test-Path $salida) { Remove-Item $salida -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

Write-Host "Publicando $nombre ($Runtime, autocontenido)..."
dotnet publish $proyecto -c $Configuracion -r $Runtime --self-contained true -p:DebugType=none -p:DebugSymbols=false -o (Join-Path $salida 'app')
if ($LASTEXITCODE -ne 0) { throw "dotnet publish fallo con codigo $LASTEXITCODE" }

# Nunca se distribuye la configuracion local del equipo de desarrollo (puede tener cadenas de conexion propias).
$local = Join-Path $salida 'app\appsettings.local.json'
if (Test-Path $local) { Remove-Item $local -Force }

foreach ($archivo in 'install.ps1', 'uninstall.ps1', 'Instalar.cmd', 'Desinstalar.cmd', 'LEEME.txt') {
    Copy-Item (Join-Path $PSScriptRoot $archivo) $salida
}
Set-Content -Path (Join-Path $salida 'version.txt') -Value $version -Encoding ascii

Write-Host 'Comprimiendo...'
Compress-Archive -Path (Join-Path $salida '*') -DestinationPath $zip -CompressionLevel Optimal

$mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Listo: $zip ($mb MB)"
