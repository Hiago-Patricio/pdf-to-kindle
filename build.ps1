$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$winmdDir = 'C:\Windows\System32\WinMetadata'

$outExe = Join-Path $root 'PdfToKindle.exe'
$sources = Get-ChildItem (Join-Path $root 'src\*.cs') | ForEach-Object { $_.FullName }

Write-Host "Compilando PdfToKindle.exe..."
& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    "/win32manifest:$root\src\app.manifest" `
    "/out:$outExe" `
    "/r:$refDir\System.dll" `
    "/r:$refDir\System.Core.dll" `
    "/r:$refDir\System.Drawing.dll" `
    "/r:$refDir\System.Windows.Forms.dll" `
    "/r:$refDir\System.Xml.dll" `
    "/r:$refDir\System.IO.Compression.dll" `
    "/r:$refDir\System.Runtime.dll" `
    "/r:$refDir\System.Runtime.WindowsRuntime.dll" `
    "/r:$refDir\System.Threading.Tasks.dll" `
    $sources

if ($LASTEXITCODE -ne 0) { throw "Erro na compilação (exit code $LASTEXITCODE)" }
$fi = Get-Item $outExe
Write-Host ("Compilado com sucesso: {0} ({1:F1} KB)" -f $fi.FullName, ($fi.Length / 1KB))
