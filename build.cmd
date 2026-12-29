@echo off
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /lib:%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll
set OPTS=/nologo /codepage:65001 /optimize+ /platform:anycpu /win32manifest:app.manifest /win32icon:app.ico %REFS%
if /i "%1"=="test" (
  "%CSC%" %OPTS% /target:exe /main:ClaudeLimit.Tests /out:tests\tests.exe src\*.cs tests\*.cs || exit /b 1
  tests\tests.exe %2
  exit /b
)
"%CSC%" %OPTS% /target:winexe /out:ClaudeLimitWidget.exe src\*.cs || exit /b 1
echo OK: ClaudeLimitWidget.exe
