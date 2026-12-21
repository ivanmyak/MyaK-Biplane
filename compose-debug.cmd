@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\compose-debug.ps1" %*
