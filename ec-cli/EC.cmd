@echo off
rem EC CLI - Lanzador alternativo (sin compilar). Doble clic o "EC.cmd" en consola.
chcp 65001 >nul
title EC CLI - Estalingrado Corp
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Start-EC.ps1" %*
if errorlevel 1 pause
