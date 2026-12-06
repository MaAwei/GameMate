@echo off
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [ERROR] csc.exe not found. .NET Framework 4.x is required.
  exit /b 1
)

if not exist "dist" mkdir "dist"

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
  /win32icon:"GameMate.ico" ^
  /out:"dist\GameMate.exe" ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  src\Native.cs src\Audio.cs src\Config.cs src\Ui.cs src\TrayFold.cs src\WidgetForm.cs src\SettingsForm.cs ^
  src\Modules\IGameMateModule.cs src\Modules\ModuleRegistry.cs src\Modules\WinGuard.cs src\Modules\ImeGuard.cs ^
  src\Program.cs

if errorlevel 1 (
  echo.
  echo [FAILED] Build failed.
  exit /b 1
)

echo.
echo [OK] dist\GameMate.exe
endlocal
