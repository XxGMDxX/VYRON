@echo off
setlocal
cd /d "%~dp0"

echo ===========================================================
echo   VYRON 1.0.10 - SELF-CONTAINED PUBLISH
echo ===========================================================
echo.

dotnet --version
if errorlevel 1 goto :nodotnet

echo Cleaning complete publish outputs...
if exist "bin\Release\VYRONPublish" rmdir /s /q "bin\Release\VYRONPublish"
if exist "bin\Release\UpdaterPublish" rmdir /s /q "bin\Release\UpdaterPublish"
if exist "bin\Release\VYRONPackage" rmdir /s /q "bin\Release\VYRONPackage"
if exist "bin\Release\VYRON-win-x64.zip" del /q "bin\Release\VYRON-win-x64.zip"

rem Remove the retired CPU catalog from developer output folders before publishing.
rem The runtime no longer reads this file; keeping an old copy beside the binary
rem makes a package look as if it still depends on a commercial CPU database.
for %%F in (
  "bin\Release\VYRONPublish\CpuSpecsCatalog.json"
  "bin\Release\VYRONPackage\CpuSpecsCatalog.json"
  "publish\Package\CpuSpecsCatalog.json"
  "publish\VYRON\CpuSpecsCatalog.json"
) do if exist %%F del /q %%F

echo Publishing win-x64 self-contained single-file...
dotnet publish -c Release -r win-x64 --self-contained true ^
  -o bin\Release\VYRONPublish ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:PublishTrimmed=false ^
  -p:DebugType=None ^
  -p:DebugSymbols=false
if errorlevel 1 goto :error

if exist bin\Release\VYRONPublish\CpuSpecsCatalog.json goto :stale_catalog

echo Publishing VYRON updater...
dotnet publish Updater\VYRON.Updater.csproj -c Release -r win-x64 --self-contained true ^
  -o bin\Release\UpdaterPublish ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -p:PublishTrimmed=false ^
  -p:DebugType=None ^
  -p:DebugSymbols=false
if errorlevel 1 goto :error

if not exist bin\Release\VYRONPackage mkdir bin\Release\VYRONPackage
copy /Y bin\Release\VYRONPublish\VYRON.exe bin\Release\VYRONPackage\VYRON.exe >nul
copy /Y bin\Release\UpdaterPublish\VYRON.Updater.exe bin\Release\VYRONPackage\VYRON.Updater.exe >nul
copy /Y Vyron_02_Cristal.png bin\Release\VYRONPackage\Vyron_02_Cristal.png >nul
copy /Y VYRON.ico bin\Release\VYRONPackage\VYRON.ico >nul
xcopy /E /I /Y Sandbox\Recipes bin\Release\VYRONPackage\Sandbox\Recipes >nul

if exist bin\Release\VYRONPackage\CpuSpecsCatalog.json goto stale_catalog
powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path 'bin\Release\VYRONPackage\*' -DestinationPath 'bin\Release\VYRON-win-x64.zip' -CompressionLevel Optimal -Force"
if errorlevel 1 goto :error
if not exist "bin\Release\VYRON-win-x64.zip" goto :error

echo.
echo ===========================================================
echo PUBLISH OK - END USERS DO NOT NEED .NET INSTALLED
echo ===========================================================
echo.
echo Output:
echo %CD%\bin\Release\VYRONPackage\
echo ZIP:
echo %CD%\bin\Release\VYRON-win-x64.zip
echo.
echo NOTE: The public edition never downloads or installs PawnIO automatically.
echo Install PawnIO separately only when motherboard/Super I/O features require it.
pause
exit /b 0

:nodotnet
echo No se encontro .NET SDK 10 en ESTA PC DE DESARROLLO.
echo El SDK solo es necesario para compilar/publicar, no para el usuario final.
pause
exit /b 1

:error
echo.
echo PUBLISH ERROR - copiame toda la salida.
pause
exit /b 1

:stale_catalog
echo.
echo PUBLISH ERROR - retired CpuSpecsCatalog.json remains in the output.
pause
exit /b 1
