@echo off
chcp 65001 >nul
setlocal

pushd "%~dp0"

echo Publishing Native AOT for win-x64...
dotnet publish "%~dp0\Yuri.Rider\Yuri.Rider.csproj" ^
  --configuration Release ^
  --runtime win-x64 ^
  --self-contained true ^
  --property:PublishDir="%~dp0publish-aot\"

if errorlevel 1 (
  echo.
  echo AOT publish failed.
  popd
  pause
  exit /b 1
)

echo.
echo AOT publish completed:
echo %~dp0publish\

echo.
echo Removing PDB files...
del /q "%~dp0publish-aot\*.pdb" 2>nul

echo PDB cleanup completed.

popd
pause
exit /b 0
