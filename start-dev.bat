@echo off
cd /d "%~dp0"
set "DOTNET_ROOT=C:\Users\16098\.dotnet"
set "PATH=C:\Users\16098\.dotnet;%PATH%"
title SteelYard-3D Launcher
echo ========================================================
echo   [1/2] Starting C# .NET 8 Backend (:5180)...
echo ========================================================
start "SteelYard3D-Backend" cmd /k ""C:\Users\16098\.dotnet\dotnet.exe" run --project backend\SteelYard3D.Api --no-restore --urls http://localhost:5180"

timeout /t 4 /nobreak >nul

echo ========================================================
echo   [2/2] Starting Three.js Frontend (:5173)...
echo ========================================================
start "SteelYard3D-Frontend" cmd /k "npm --prefix frontend run dev"

timeout /t 2 /nobreak >nul
start "" "http://localhost:5173"
echo Done! Browser opened at http://localhost:5173
