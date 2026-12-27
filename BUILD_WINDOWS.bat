@echo off
setlocal
cd /d "%~dp0"

echo ===================================================
echo  SVXPLAYER BY PY2PE-Junior - build Windows x64
echo ===================================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERRO: .NET SDK nao encontrado.
  echo Instale o .NET 8 SDK x64 e execute este arquivo novamente.
  pause
  exit /b 1
)

dotnet restore SVXPlayer.csproj -r win-x64
if errorlevel 1 goto :fail

dotnet publish SVXPlayer.csproj -c Release -r win-x64 --no-restore --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
if errorlevel 1 goto :fail

echo.
echo PRONTO.
echo EXE em:
echo bin\Release\net8.0-windows\win-x64\publish\SVXPLAYER.exe
explorer "bin\Release\net8.0-windows\win-x64\publish"
pause
exit /b 0

:fail
echo.
echo O build falhou. Copie a mensagem de erro e envie para ajuste.
pause
exit /b 1
