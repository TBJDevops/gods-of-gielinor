@echo off
title Gods of Gielinor server
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0host.ps1" %*
if errorlevel 1 pause
