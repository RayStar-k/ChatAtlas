@echo off
dotnet run --project "%~dp0src\ChatAtlas.Desktop" -- %*
if errorlevel 1 pause
