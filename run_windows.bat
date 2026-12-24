@echo off
setlocal
cd /d "%~dp0"

set "VENV_DIR=%~dp0.venv"
set "VENV_PY=%VENV_DIR%\Scripts\python.exe"

if exist "%VENV_PY%" goto run

rem Find a real Python 3 installation (ignoring the Microsoft Store stub)
set "SYS_PY="
where py >nul 2>nul
if not errorlevel 1 (
    py -3 -c "import sys; assert sys.version_info >= (3, 8)" >nul 2>nul
    if not errorlevel 1 set "SYS_PY=py -3"
)
if "%SYS_PY%"=="" (
    where python >nul 2>nul
    if not errorlevel 1 (
        python -c "import sys; assert sys.version_info >= (3, 8)" >nul 2>nul
        if not errorlevel 1 set "SYS_PY=python"
    )
)

if "%SYS_PY%"=="" (
    echo ==============================================================
    echo   Python 3.8+ not found / Python 3.8+ nao encontrado
    echo ==============================================================
    echo.
    echo   Install Python easily via winget:
    echo     winget install -e --id Python.Python.3.12
    echo.
    echo   Or download from: https://www.python.org/downloads/
    echo   (Check "Add python.exe to PATH" during installation)
    echo.
    pause
    exit /b 1
)

echo [1/2] Creating virtual environment (.venv)...
%SYS_PY% -m venv "%VENV_DIR%"
if errorlevel 1 (
    echo Failed to create virtual environment.
    pause
    exit /b 1
)

echo [2/2] Installing dependencies (PyMuPDF & Pillow)...
"%VENV_PY%" -m pip install --upgrade pip >nul 2>nul
"%VENV_PY%" -m pip install -r "%~dp0requirements.txt"
if errorlevel 1 (
    echo Failed to install dependencies.
    pause
    exit /b 1
)

:run
"%VENV_PY%" -m pdf_to_kindle %*
if errorlevel 1 pause
