@echo off
title DCS-ATC Warbirds Mod — Uninstaller
echo ============================================================================
echo   DCS-ATC Warbirds Mod (1944 USAAF Edition) — Uninstall to Stock DCS-ATC
echo ============================================================================
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-WarbirdsMod.ps1" -Uninstall
echo.
pause
