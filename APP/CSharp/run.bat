@echo off
cd /d "%~dp0"
dotnet run --configuration Release --project Chomik.csproj
pause
