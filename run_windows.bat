@echo off
setlocal
cd /d "%~dp0"

set "VENV_DIR=%~dp0.venv"
set "VENV_PY=%VENV_DIR%\Scripts\python.exe"

if exist "%VENV_PY%" goto run

set "PY_EXE="
set "PY_ARG="

rem 1. Try py launcher
where py >nul 2>nul
if errorlevel 1 goto try_python
py -3 -c "import sys; assert sys.version_info[0]>=3 and sys.version_info[1]>=8" >nul 2>nul
if errorlevel 1 goto try_python
set "PY_EXE=py"
set "PY_ARG=-3"
goto create_venv

:try_python
rem 2. Try python on PATH (skipping Microsoft Store stub)
where python >nul 2>nul
if errorlevel 1 goto try_local_dirs
python -c "import sys; assert sys.version_info[0]>=3 and sys.version_info[1]>=8" >nul 2>nul
if errorlevel 1 goto try_local_dirs
set "PY_EXE=python"
goto create_venv

:try_local_dirs
rem 3. Search standard Windows Python install folders
for /d %%D in ("%LOCALAPPDATA%\Programs\Python\Python3*" "C:\Program Files\Python3*" "C:\Python3*") do call :check_dir "%%~fD"
if not "%PY_EXE%"=="" goto create_venv
goto no_python

:check_dir
if not "%PY_EXE%"=="" goto :eof
if not exist "%~1\python.exe" goto :eof
"%~1\python.exe" -c "import sys; assert sys.version_info[0]>=3 and sys.version_info[1]>=8" >nul 2>nul
if errorlevel 1 goto :eof
set "PY_EXE=%~1\python.exe"
goto :eof

:no_python
echo ==============================================================
echo   Python 3.8+ not found / Python 3.8+ nao encontrado
echo ==============================================================
echo.
echo   Install Python easily via winget:
echo     winget install -e --id Python.Python.3.12
echo.
echo   Or download from: https://www.python.org/downloads/
echo   Note: Check "Add python.exe to PATH" during installation.
echo.
pause
exit /b 1

:create_venv
echo [1/2] Creating virtual environment...
"%PY_EXE%" %PY_ARG% -m venv "%VENV_DIR%"
if errorlevel 1 goto venv_err

echo [2/2] Installing dependencies: PyMuPDF and Pillow...
"%VENV_PY%" -m pip install --upgrade pip >nul 2>nul
"%VENV_PY%" -m pip install -r "%~dp0requirements.txt"
if errorlevel 1 goto pip_err
goto run

:venv_err
echo Error: failed to create virtual environment.
pause
exit /b 1

:pip_err
echo Error: failed to install dependencies.
pause
exit /b 1

:run
"%VENV_PY%" -m pdf_to_kindle %*
if errorlevel 1 pause
