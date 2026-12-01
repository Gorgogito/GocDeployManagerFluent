<#
.SYNOPSIS
    Desinstala GocDeployManager del usuario actual.
.PARAMETER EliminarDatos
    Elimina tambien la configuracion local (appsettings.local.json) y la carpeta Data (clonados, logs),
    y las preferencias del usuario (%APPDATA%\GocDeployManager). Por defecto se conservan.
#>
param(
    [switch]$EliminarDatos
)

$ErrorActionPreference = 'Stop'

$destino = $PSScriptRoot

Get-Process -Name 'GocDeployManager' -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path -like "$destino*" } |
    ForEach-Object { $_ | Stop-Process -Force; $_.WaitForExit(10000) | Out-Null }

# Accesos directos y registro.
$accesos = @(
    (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\GocDeployManager.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Desktop')) 'GocDeployManager.lnk')
)
foreach ($acceso in $accesos) { if (Test-Path $acceso) { Remove-Item $acceso -Force } }

$claveRegistro = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GocDeployManager'
if (Test-Path $claveRegistro) { Remove-Item $claveRegistro -Recurse -Force }

# Archivos de la aplicacion (este script y su .cmd se eliminan al final, desde fuera).
$conservar = @()
if (-not $EliminarDatos) { $conservar = @('Data', 'appsettings.local.json') }

Get-ChildItem -Path $destino -Force |
    Where-Object { $conservar -notcontains $_.Name -and $_.Name -notin @('uninstall.ps1', 'Desinstalar.cmd') } |
    ForEach-Object { Remove-Item $_.FullName -Recurse -Force }

if ($EliminarDatos) {
    $preferencias = Join-Path $env:APPDATA 'GocDeployManager'
    if (Test-Path $preferencias) { Remove-Item $preferencias -Recurse -Force }
}

# Un script no puede borrarse a si mismo mientras corre: lo borra un proceso aparte, ya desacoplado.
if ($conservar.Count -eq 0) {
    $limpieza = 'ping 127.0.0.1 -n 3 >nul & rmdir /s /q "{0}"' -f $destino
}
else {
    $limpieza = 'ping 127.0.0.1 -n 3 >nul & del /f /q "{0}\uninstall.ps1" "{0}\Desinstalar.cmd"' -f $destino
}
Start-Process -FilePath 'cmd.exe' -ArgumentList '/c', $limpieza -WindowStyle Hidden

Write-Host 'GocDeployManager desinstalado.'
if ($conservar.Count -gt 0) {
    Write-Host "Se conservo la configuracion local y los datos en $destino (use -EliminarDatos para borrarlos)."
}
