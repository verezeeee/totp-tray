@echo off
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll /r:System.Web.Extensions.dll
if not exist bin mkdir bin
"%CSC%" /nologo /codepage:65001 /optimize+ /warn:4 /target:winexe /main:TotpTray.Program /out:bin\TotpTray.exe %REFS% src\*.cs || exit /b 1
"%CSC%" /nologo /codepage:65001 /warn:4 /target:exe /main:TotpTray.Tests /out:bin\Tests.exe %REFS% src\*.cs tests\*.cs || exit /b 1
bin\Tests.exe bin
