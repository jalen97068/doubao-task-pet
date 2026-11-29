@echo off
setlocal
set ROOT=%~dp0

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
echo [1/3] compile temp exe...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:"%ROOT%_tmp.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /win32manifest:"%ROOT%src\app.manifest" "%ROOT%src\DoubaoPet.cs"
if errorlevel 1 goto fail
echo [2/3] make icon...
"%ROOT%_tmp.exe" --export-icon "%ROOT%assets\DoubaoPet.ico"
echo [3/3] compile final exe...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:"%ROOT%DoubaoPet.exe" /win32icon:"%ROOT%assets\DoubaoPet.ico" /resource:"%ROOT%assets\pet\pet_run.png",pet_run.png /resource:"%ROOT%assets\pet\pet_done.png",pet_done.png /r:System.Windows.Forms.dll /r:System.Drawing.dll /win32manifest:"%ROOT%src\app.manifest" "%ROOT%src\DoubaoPet.cs"
if errorlevel 1 goto fail
del /q "%ROOT%_tmp.exe" 2>nul
echo.
echo BUILD OK: %ROOT%DoubaoPet.exe
exit /b 0
:fail
echo.
echo BUILD FAILED.
exit /b 1
