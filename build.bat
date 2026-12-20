@echo off
chcp 65001 >nul
rem Recompile MultiPresence.exe (il faut le SDK .NET 10). Quitte l'appli avant : l'exe en cours d'utilisation ne peut pas être remplacé.
cd /d "%~dp0"
dotnet publish src -c Release --nologo || goto :err
copy /y "src\bin\Release\net10.0-windows\win-x64\publish\MultiPresence.exe" . >nul || goto :err
echo.
echo   OK : MultiPresence.exe mis a jour.
pause
exit /b 0
:err
echo.
echo   Echec de la compilation (voir ci-dessus).
pause
exit /b 1
