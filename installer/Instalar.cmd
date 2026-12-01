@echo off
rem Instala GocDeployManager para el usuario actual (sin permisos de administrador).
rem Todos los argumentos se pasan a install.ps1, por ejemplo:
rem   Instalar.cmd -CadenaConexion "Server=SERVIDOR\INSTANCIA;Database=GocDeployManager;Integrated Security=true;TrustServerCertificate=true;"
rem   Instalar.cmd -AccesoDirectoEscritorio
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
if errorlevel 1 (
  echo.
  echo La instalacion fallo. Revise el mensaje anterior.
)
pause
