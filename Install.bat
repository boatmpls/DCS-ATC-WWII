@echo off
title DCS-ATC Warbirds (1944 USAAF Edition) — Installer
echo ============================================================================
echo   DCS-ATC Warbirds (1944 USAAF Edition) — All-in-One Installer / Updater
echo   Powered by Iceman1991's DCS-ATC (now DCS Theatre Control)
echo ============================================================================
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-WarbirdsMod.ps1"
echo.
pause
