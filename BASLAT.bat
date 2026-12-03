@echo off
title KolayPOS - Sade & Mobil POS Sunucusu
cd /d "%~dp0"
echo.
echo  KolayPOS baslatiliyor...
echo  (Not: Telefondan erisim icin Windows Guvenlik Duvari uyarisi cikarsa "Izin Ver" deyin.)
echo.
if exist "%~dp0App\KolayPOS.exe" (
    "%~dp0App\KolayPOS.exe"
) else (
    dotnet run --project "%~dp0KolayPOS.csproj" -c Release
)
pause
