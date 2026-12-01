@echo off
rem Runs dev.ps1 without changing PowerShell's execution policy (this machine only allows signed scripts).
rem Usage: dev           everything
rem        dev -NoDesktop  Postgres and the API only
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0dev.ps1" %*
