@echo off
title DCS-ATC Warbirds Mod — Installer
echo ============================================================================
echo   DCS-ATC Warbirds Mod (1944 USAAF Edition) — Installer / Updater
echo ============================================================================
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-WarbirdsMod.ps1"
echo.
pause
