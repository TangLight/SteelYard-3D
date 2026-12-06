@echo off
chcp 65001 >nul
set "DOTNET_ROOT=C:\Users\16098\.dotnet"
set "PATH=C:\Users\16098\.dotnet;%PATH%"
title SteelYard-3D 一键启动器
echo ========================================================
echo   正在启动 SteelYard-3D 后端 (C# .NET 8 WebAPI :5180)...
echo ========================================================
start "SteelYard3D-Backend" cmd /k "set DOTNET_ROOT=C:\Users\16098\.dotnet&& "C:\Users\16098\.dotnet\dotnet.exe" run --project "%~dp0backend\SteelYard3D.Api" --no-restore --urls http://localhost:5180"

timeout /t 4 /nobreak >nul

echo ========================================================
echo   正在启动 SteelYard-3D 前端 (Three.js 数字孪生 :5173)...
echo ========================================================
start "SteelYard3D-Frontend" cmd /k "npm --prefix "%~dp0frontend" run dev"

timeout /t 2 /nobreak >nul
start "" "http://localhost:5173"
echo 启动完成！浏览器已自动打开 http://localhost:5173
