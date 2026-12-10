@echo off
title KolayPOS - Sade & Mobil POS Sunucusu
cd /d "%~dp0"
if exist "%USERPROFILE%\.dotnet\dotnet.exe" (
    set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
    set "PATH=%USERPROFILE%\.dotnet;%PATH%"
)
echo.
echo  KolayPOS baslatiliyor (MariaDB Portable)...
echo  (Not: Telefondan erisim icin Windows Guvenlik Duvari uyarisi cikarsa "Izin Ver" deyin.)
echo.
if exist "%~dp0App\KolayPOS.exe" (
    start "" "%~dp0App\KolayPOS.exe"
) else (
    dotnet run --project "%~dp0KolayPOS.csproj" -c Release
    pause
)
