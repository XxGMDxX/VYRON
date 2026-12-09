@echo off
setlocal
cd /d "%~dp0"

echo ===========================================================
echo   VYRON 1.0.0 - CLEAN BUILD
echo ===========================================================
echo.

dotnet --version
if errorlevel 1 goto :nodotnet

echo.
echo [1/4] Limpiando bin y obj anteriores...
if exist bin rmdir /s /q bin
if exist obj rmdir /s /q obj

echo [2/4] Restaurando paquetes...
dotnet restore
if errorlevel 1 goto :error

echo [3/4] Compilando Release...
dotnet build -c Release --no-restore
if errorlevel 1 goto :error

echo [4/4] Verificando ejecutable...
if not exist "%CD%\bin\Release\net10.0-windows\VYRON.exe" goto :error

echo.
echo ===========================================================
echo BUILD OK - VYRON 1.0.0
echo ===========================================================
echo.
echo IMPORTANTE: al abrir, la barra de titulo debe decir:
echo VYRON 1.0.0
echo.
echo EXE:
echo %CD%\bin\Release\net10.0-windows\VYRON.exe
echo.
echo OEM / EC Lab esta dentro de Motherboard ^> Super I/O / EC.
echo.
pause
exit /b 0

:nodotnet
echo No se encontro .NET SDK.
pause
exit /b 1

:error
echo.
echo BUILD ERROR - copiame toda la salida.
pause
exit /b 1
