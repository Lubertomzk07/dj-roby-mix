@echo off
rem Compila o DJ ROBY MIX no Windows usando o compilador C# que ja vem
rem com o .NET Framework 4.0+ (nao precisa instalar nada).
rem Gera dist\DJ-ROBY-MIX.exe e a copia "dist\DJ ROBY MIX 32bit.exe"
rem (o mesmo programa, nome separado para PC antigo/32 bits).
setlocal
cd /d "%~dp0"

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo ERRO: csc.exe do .NET Framework 4.0 nao encontrado.
  echo Instale o .NET Framework 4.x da Microsoft e tente de novo.
  exit /b 1
)

if not exist dist mkdir dist

"%CSC%" /target:winexe /platform:anycpu /optimize+ /out:dist\DJ-ROBY-MIX.exe ^
  /win32icon:icone-roby-dj-mix.ico ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll ^
  /resource:assets\logo.png,logo.png /resource:assets\capa.jpg,capa.jpg /resource:assets\banner.jpg,banner.jpg /resource:assets\logo-app.png,logo-app.png ^
  src\Programa.cs
if errorlevel 1 (
  echo ERRO na compilacao.
  exit /b 1
)

copy /y dist\DJ-ROBY-MIX.exe "dist\DJ ROBY MIX 32bit.exe" >nul
echo Pronto: dist\DJ-ROBY-MIX.exe e "dist\DJ ROBY MIX 32bit.exe"
endlocal
