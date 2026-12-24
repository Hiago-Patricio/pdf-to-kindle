$ErrorActionPreference = 'Stop'
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $ScriptDir

$VenvDir = Join-Path $ScriptDir '.venv'
$VenvPy  = Join-Path $VenvDir 'Scripts\python.exe'

function Test-RealPython([string]$Exe, [string[]]$PrefixArgs = @()) {
    try {
        $allArgs = $PrefixArgs + @('-c', 'import sys; raise SystemExit(0 if sys.version_info >= (3, 8) else 1)')
        & $Exe @allArgs *> $null
        return ($LASTEXITCODE -eq 0)
    } catch {
        return $false
    }
}

if (-not (Test-Path $VenvPy)) {
    $PyExe = $null
    $PyPrefix = @()

    if (Get-Command py -ErrorAction SilentlyContinue) {
        if (Test-RealPython 'py' @('-3')) { $PyExe = 'py'; $PyPrefix = @('-3') }
    }
    if (-not $PyExe -and (Get-Command python -ErrorAction SilentlyContinue)) {
        if (Test-RealPython 'python') { $PyExe = 'python' }
    }
    if (-not $PyExe) {
        $searchDirs = @(
            "$env:LOCALAPPDATA\Programs\Python\Python3*",
            'C:\Program Files\Python3*',
            'C:\Python3*'
        )
        foreach ($pattern in $searchDirs) {
            foreach ($dir in (Get-Item $pattern -ErrorAction SilentlyContinue | Sort-Object Name -Descending)) {
                $cand = Join-Path $dir.FullName 'python.exe'
                if ((Test-Path $cand) -and (Test-RealPython $cand)) {
                    $PyExe = $cand
                    break
                }
            }
            if ($PyExe) { break }
        }
    }

    if (-not $PyExe) {
        Write-Host '==============================================================' -ForegroundColor Yellow
        Write-Host '  Python 3.8+ not found / Python 3.8+ nao encontrado' -ForegroundColor Yellow
        Write-Host '==============================================================' -ForegroundColor Yellow
        Write-Host ''
        Write-Host '  Install Python easily via winget:'
        Write-Host '    winget install -e --id Python.Python.3.12' -ForegroundColor Cyan
        Write-Host ''
        Write-Host '  Or download from: https://www.python.org/downloads/'
        Write-Host '  Note: Check "Add python.exe to PATH" during installation.'
        exit 1
    }

    Write-Host '[1/2] Creating virtual environment (.venv)...'
    & $PyExe @($PyPrefix + @('-m', 'venv', $VenvDir))
    if ($LASTEXITCODE -ne 0) { throw 'Failed to create virtual environment.' }

    Write-Host '[2/2] Installing dependencies (PyMuPDF & Pillow)...'
    & $VenvPy -m pip install --upgrade pip *> $null
    & $VenvPy -m pip install -r (Join-Path $ScriptDir 'requirements.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Failed to install dependencies.' }
}

& $VenvPy -m pdf_to_kindle @args
exit $LASTEXITCODE
