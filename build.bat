@echo off
rem Requires: .NET SDK and Inno Setup on the BUILD machine only.
dotnet publish SoundReplay.csproj -c Release -o publish || goto :err

set ISCC=
for %%V in (7 6) do (
  if exist "%ProgramFiles%\Inno Setup %%V\ISCC.exe" if not defined ISCC set ISCC="%ProgramFiles%\Inno Setup %%V\ISCC.exe"
  if exist "%ProgramFiles(x86)%\Inno Setup %%V\ISCC.exe" if not defined ISCC set ISCC="%ProgramFiles(x86)%\Inno Setup %%V\ISCC.exe"
  if exist "%LocalAppData%\Programs\Inno Setup %%V\ISCC.exe" if not defined ISCC set ISCC="%LocalAppData%\Programs\Inno Setup %%V\ISCC.exe"
)
if not defined ISCC (echo Inno Setup ISCC.exe not found & goto :err)

%ISCC% installer.iss || goto :err
echo.
echo Done: installer_output\SoundReplay-Setup.exe
pause
exit /b 0
:err
echo BUILD FAILED
pause
exit /b 1
