@echo off
rem Wraps publish.ps1: the PowerShell execution policy blocks running .ps1 files directly on this machine.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish.ps1" %*
