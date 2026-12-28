@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo .NET Framework 4.x mit C#-Compiler fehlt.
    goto fail
)
if not exist bin mkdir bin
set "FLAGS=/nologo /codepage:65001 /optimize+ /warnaserror+"
set "CORE=src\Wave.cs src\Pitch.cs src\PolyPitch.cs src\Midi.cs src\Analysis.cs src\Separation.cs src\Arrangement.cs src\Accompaniment.cs src\Drums.cs"
"%CSC%" %FLAGS% /target:exe /out:bin\WAV2SID65-CLI.exe %CORE% src\Cli.cs || goto fail
"%CSC%" %FLAGS% /target:winexe /out:bin\WAV2SID65.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll %CORE% src\Window.cs || goto fail
if /I "%~1"=="test" (
    "%CSC%" %FLAGS% /target:exe /out:bin\Tests.exe %CORE% tests\Tests.cs || goto fail
    bin\Tests.exe || goto fail
)
popd
exit /b 0
:fail
popd
exit /b 1
