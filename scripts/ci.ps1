<#
.SYNOPSIS
  Integracion continua de GocDeployManager: comprueba herramientas, compila y ejecuta TODAS las pruebas
  (incluida la corrida real de punta a punta con git, MSBuild y SQL Server LocalDB). Sirve igual en una PC
  de desarrollo que en un servidor de CI.

.PARAMETER Empaquetar
  Si todo pasa, genera tambien el ZIP de distribucion (installer\publish.ps1).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\ci.ps1
#>
param(
    [switch]$Empaquetar,
    [string]$Configuracion = 'Release',
    [string]$Resultados = 'artifacts\test-results'
)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)

function Paso([string]$texto) { Write-Host ""; Write-Host "=== $texto ===" -ForegroundColor Cyan }
function Fallar([string]$texto) { Write-Host "ERROR: $texto" -ForegroundColor Red; exit 1 }

Paso 'Herramientas necesarias'

# global.json fija el SDK de .NET 10 (sin versiones preliminares).
$sdk = (& dotnet --version) 2>&1
if ($LASTEXITCODE -ne 0) { Fallar "No se pudo ejecutar dotnet con el SDK que pide global.json: $sdk" }
Write-Host "SDK de .NET: $sdk"

$git = (& git --version) 2>&1
if ($LASTEXITCODE -ne 0) { Fallar 'Falta git en el PATH: las pruebas de punta a punta lo necesitan.' }
Write-Host $git

$msbuildFramework = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'
if (-not (Test-Path $msbuildFramework)) { Fallar "Falta $msbuildFramework (MSBuild de .NET Framework): las pruebas de punta a punta lo necesitan." }
Write-Host "MSBuild de .NET Framework: $msbuildFramework"

$localdb = Get-Command sqllocaldb -ErrorAction SilentlyContinue
if (-not $localdb) { Fallar 'Falta SQL Server LocalDB (sqllocaldb): las pruebas de Infrastructure y de punta a punta lo necesitan.' }
$instancias = (& sqllocaldb info) -join ' '
if ($instancias -notmatch 'MSSQLLocalDB') {
    Write-Host 'Creando la instancia MSSQLLocalDB...'
    & sqllocaldb create MSSQLLocalDB -s | Out-Host
    if ($LASTEXITCODE -ne 0) { Fallar 'No se pudo crear la instancia MSSQLLocalDB.' }
}
else { & sqllocaldb start MSSQLLocalDB | Out-Host }
Write-Host 'SQL Server LocalDB: MSSQLLocalDB disponible.'

Paso "Compilar ($Configuracion)"
& dotnet build GocDeployManager.slnx -c $Configuracion --nologo -v minimal
if ($LASTEXITCODE -ne 0) { Fallar 'La compilacion fallo.' }

Paso 'Ejecutar pruebas'
if (Test-Path $Resultados) { Remove-Item $Resultados -Recurse -Force }
New-Item -ItemType Directory -Force $Resultados | Out-Null
& dotnet test GocDeployManager.slnx -c $Configuracion --no-build --nologo `
    --logger "trx;LogFilePrefix=resultados" --results-directory $Resultados
if ($LASTEXITCODE -ne 0) { Fallar "Hay pruebas que fallan (detalle en $Resultados)." }

if ($Empaquetar) {
    Paso 'Generar paquete de distribucion'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot '..\installer\publish.ps1')
    if ($LASTEXITCODE -ne 0) { Fallar 'No se pudo generar el paquete.' }
}

Paso 'Todo correcto'
exit 0
