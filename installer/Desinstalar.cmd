@echo off
rem Desinstala GocDeployManager. Use "Desinstalar.cmd -EliminarDatos" para borrar tambien configuracion y datos.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1" %*
pause
