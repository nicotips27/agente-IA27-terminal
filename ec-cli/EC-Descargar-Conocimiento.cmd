@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Descargar-Conocimiento.ps1" %*
exit /b %ERRORLEVEL%
