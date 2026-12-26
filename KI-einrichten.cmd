@echo off
setlocal
pushd "%~dp0" || exit /b 1
echo WAV2SID65 - Hybrid Demucs fuer Windows x64
echo Python, CPU-Pakete und Modell werden im Projekt unter .ki eingerichtet.
set "UV_CACHE_DIR=%CD%\.ki\cache"
set "UV_PYTHON_INSTALL_DIR=%CD%\.ki\python"
set "UV_HTTP_TIMEOUT=180"
set "UV_PYTHON_INSTALL_REGISTRY=0"
set "UV_PYTHON_INSTALL_BIN=0"
set "UV=.ki\uv.exe"
set "PY=.ki\env\Scripts\python.exe"
if not exist .ki mkdir .ki
if exist "%UV%" goto runtime
echo [1/3] Lade uv von PyPI und pruefe SHA-256 ...
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12; $info=Invoke-RestMethod 'https://pypi.org/pypi/uv/0.9.26/json'; $url=($info.urls | Where-Object filename -eq 'uv-0.9.26-py3-none-win_amd64.whl').url; $zip='.ki\uv.zip'; Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $zip; $file=[IO.Path]::GetFullPath($zip); $hash=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([IO.File]::ReadAllBytes($file))).Replace('-',''); if ($hash -ne '0315fc321f5644b12118f9928086513363ed9b29d74d99f1539fda1b6b5478ab') {throw 'Pruefsumme ungueltig'}; Add-Type -AssemblyName System.IO.Compression.FileSystem; $archive=[IO.Compression.ZipFile]::OpenRead($file); try { $exe=$archive.Entries | Where-Object Name -eq 'uv.exe' | Select-Object -First 1; [IO.Compression.ZipFileExtensions]::ExtractToFile($exe,[IO.Path]::GetFullPath('.ki\uv.exe'),$true) } finally { $archive.Dispose() }" || goto fail
:runtime
echo [2/3] Installiere Python 3.12 und CPU-Pakete ...
if not exist "%PY%" (
    "%UV%" venv --no-config --managed-python --python 3.12 .ki\env || goto fail
)
"%UV%" pip install --no-config --python "%PY%" --only-binary :all: --index https://download.pytorch.org/whl/cpu "torch==2.8.0+cpu" "torchaudio==2.8.0+cpu" "numpy==2.2.6" "soundfile==0.13.1" "soxr==0.5.0.post1" || goto fail
echo [3/3] Lade Hybrid Demucs und teste vier Spuren mit einem Pruefton ...
"%PY%" -I -X utf8 ai\separate.py --check || goto fail
echo OK>.ki\ready-1c
echo Einrichtung abgeschlossen. WAV2SID65 kann jetzt Spuren trennen.
popd
if /I not "%~1"=="--batch" pause
exit /b 0
:fail
echo Einrichtung fehlgeschlagen. Bitte die Meldung oben beachten und erneut versuchen.
popd
if /I not "%~1"=="--batch" pause
exit /b 1
