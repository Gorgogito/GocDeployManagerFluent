<#
.SYNOPSIS
    Instala GocDeployManager para el usuario actual. No requiere permisos de administrador.
.DESCRIPTION
    Copia la aplicacion a %LOCALAPPDATA%\Programs\GocDeployManager (o -Destino), crea el acceso directo
    en el menu Inicio y registra la desinstalacion en "Aplicaciones instaladas" (solo para este usuario).
    Al actualizar conserva la configuracion local (appsettings.local.json) y la carpeta Data.
.PARAMETER Destino
    Carpeta de instalacion. Por defecto %LOCALAPPDATA%\Programs\GocDeployManager.
.PARAMETER CadenaConexion
    Cadena de conexion a SQL Server. Si se indica, se escribe en appsettings.local.json.
    Sin este parametro se conserva la configuracion existente (o, en una instalacion nueva, queda
    el valor de ejemplo de appsettings.json, que debe editarse).
.PARAMETER AccesoDirectoEscritorio
    Crea ademas un acceso directo en el escritorio.
.PARAMETER Reiniciar
    Al terminar, abre la aplicacion (lo usa la actualizacion automatica).
.PARAMETER SinAccesos
    No crea accesos directos (util para pruebas o despliegues automatizados).
#>
param(
    [string]$Destino = (Join-Path $env:LOCALAPPDATA 'Programs\GocDeployManager'),
    [string]$CadenaConexion,
    [switch]$AccesoDirectoEscritorio,
    [switch]$SinAccesos,
    [switch]$Reiniciar
)

$ErrorActionPreference = 'Stop'

$origen = Join-Path $PSScriptRoot 'app'
if (-not (Test-Path (Join-Path $origen 'GocDeployManager.exe'))) {
    throw "No se encontro la carpeta 'app' junto a este script. Descomprima el ZIP completo antes de instalar."
}

$version = '0.0.0'
$archivoVersion = Join-Path $PSScriptRoot 'version.txt'
if (Test-Path $archivoVersion) { $version = (Get-Content $archivoVersion -Raw).Trim() }

$exeDestino = Join-Path $Destino 'GocDeployManager.exe'

# 1) Cerrar la aplicacion si esta abierta desde esa carpeta (un exe en uso no se puede reemplazar).
Get-Process -Name 'GocDeployManager' -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path -like "$Destino*" } |
    ForEach-Object {
        Write-Host 'Cerrando GocDeployManager...'
        $_ | Stop-Process -Force
        $_.WaitForExit(10000) | Out-Null
    }

# 2) Copiar archivos. La configuracion local y los datos del usuario no se tocan.
$existente = Test-Path $exeDestino
New-Item -ItemType Directory -Force -Path $Destino | Out-Null
Write-Host ("{0} en {1}..." -f $(if ($existente) { 'Actualizando' } else { 'Instalando' }), $Destino)

Get-ChildItem -Path $origen -Force | ForEach-Object {
    Copy-Item -Path $_.FullName -Destination $Destino -Recurse -Force
}
Copy-Item (Join-Path $PSScriptRoot 'uninstall.ps1') $Destino -Force
Copy-Item (Join-Path $PSScriptRoot 'Desinstalar.cmd') $Destino -Force
if (Test-Path $archivoVersion) { Copy-Item $archivoVersion $Destino -Force }

# 3) Configuracion local de la conexion.
$rutaLocal = Join-Path $Destino 'appsettings.local.json'
if ($CadenaConexion) {
    $json = [ordered]@{ CadenaConexionSqlServer = $CadenaConexion } | ConvertTo-Json
    Set-Content -Path $rutaLocal -Value $json -Encoding utf8
    Write-Host 'Cadena de conexion guardada en appsettings.local.json.'
}
elseif (-not (Test-Path $rutaLocal)) {
    Write-Warning "No se configuro la conexion a SQL Server. Edite $Destino\appsettings.json (o cree appsettings.local.json) antes de usar la aplicacion."
}

# 4) Accesos directos.
if (-not $SinAccesos) {
    $shell = New-Object -ComObject WScript.Shell
    $carpetaInicio = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'

    $destinos = @(Join-Path $carpetaInicio 'GocDeployManager.lnk')
    if ($AccesoDirectoEscritorio) { $destinos += (Join-Path ([Environment]::GetFolderPath('Desktop')) 'GocDeployManager.lnk') }

    foreach ($ruta in $destinos) {
        $acceso = $shell.CreateShortcut($ruta)
        $acceso.TargetPath = $exeDestino
        $acceso.WorkingDirectory = $Destino
        $acceso.IconLocation = $exeDestino
        $acceso.Description = 'GocDeployManager - despliegue desde Bitbucket'
        $acceso.Save()
    }
}

# 5) Registro de desinstalacion (solo usuario actual: HKCU, sin administrador).
$claveRegistro = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GocDeployManager'
New-Item -Path $claveRegistro -Force | Out-Null
$comandoDesinstalar = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "{0}"' -f (Join-Path $Destino 'uninstall.ps1')
$valores = @{
    DisplayName     = 'GocDeployManager'
    DisplayVersion  = $version
    Publisher       = 'GocDeployManager'
    InstallLocation = $Destino
    DisplayIcon     = $exeDestino
    UninstallString = $comandoDesinstalar
    NoModify        = 1
    NoRepair        = 1
}
foreach ($nombre in $valores.Keys) {
    $tipo = if ($valores[$nombre] -is [int]) { 'DWord' } else { 'String' }
    New-ItemProperty -Path $claveRegistro -Name $nombre -Value $valores[$nombre] -PropertyType $tipo -Force | Out-Null
}

Write-Host ''
Write-Host "GocDeployManager $version instalado en $Destino"

if ($Reiniciar) { Start-Process -FilePath $exeDestino -WorkingDirectory $Destino }
