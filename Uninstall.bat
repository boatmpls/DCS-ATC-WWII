@echo off
title DCS-ATC Warbirds (1944 USAAF Edition) — Uninstaller
echo ============================================================================
echo   DCS-ATC Warbirds (1944 USAAF Edition) — Uninstaller
echo ============================================================================
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-WarbirdsMod.ps1" -Uninstall
echo.
pause
