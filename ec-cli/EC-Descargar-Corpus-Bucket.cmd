@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Descargar-Corpus-Bucket.ps1" %*
exit /b %ERRORLEVEL%