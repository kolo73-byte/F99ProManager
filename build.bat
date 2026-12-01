@echo off
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Compilatore C# di .NET Framework 4 non trovato in %WINDIR%\Microsoft.NET
  pause
  exit /b 1
)

echo Compilazione di F99ProManager.exe ...
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu /out:F99ProManager.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  src\*.cs > build.log 2>&1

if errorlevel 1 (
  type build.log
  echo.
  echo COMPILAZIONE NON RIUSCITA. Copia il contenuto di build.log e invialo a Claude.
  pause
  exit /b 1
)

type build.log
echo.
echo Fatto: F99ProManager.exe e' pronto in questa cartella.
pause
