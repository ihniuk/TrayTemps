param(
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

$libDir = Join-Path $root "lib"
$lhmDll = Join-Path $libDir "LibreHardwareMonitorLib.dll"

# Auto-fetch LibreHardwareMonitorLib v0.9.6 if lib/ is not present (e.g. fresh git clone or CI)
if (-not (Test-Path $lhmDll)) {
    Write-Host "Fetching LibreHardwareMonitor v0.9.6 dependencies..." -ForegroundColor Cyan
    New-Item -ItemType Directory -Force -Path $libDir | Out-Null
    $tmpDir = Join-Path $root "_lhm_fetch"
    New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null
    $zipPath = Join-Path $tmpDir "lhm.zip"
    Invoke-WebRequest -Uri "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip" -OutFile $zipPath -UseBasicParsing
    Expand-Archive -Path $zipPath -DestinationPath (Join-Path $tmpDir "extracted") -Force
    $exclude = @("Aga.Controls.dll", "OxyPlot.dll", "OxyPlot.WindowsForms.dll", "Microsoft.Win32.TaskScheduler.dll")
    Get-ChildItem (Join-Path $tmpDir "extracted\*.dll") | Where-Object { $exclude -notcontains $_.Name } | Copy-Item -Destination $libDir -Force
    Remove-Item $tmpDir -Recurse -Force
}

$outExe = Join-Path $root "TrayTemps.exe"
$iconPath = Join-Path $root "assets\TrayTemps.ico"
$srcFiles = Get-ChildItem (Join-Path $root "src") -Filter "*.cs" | Select-Object -ExpandProperty FullName

$argsList = @(
    "/nologo"
    "/target:winexe"
    "/optimize+"
    "/platform:x64"
    "/out:$outExe"
    "/reference:System.dll"
    "/reference:System.Core.dll"
    "/reference:System.Drawing.dll"
    "/reference:System.Windows.Forms.dll"
    "/reference:System.Management.dll"
    "/reference:$lhmDll"
)
if (Test-Path $iconPath) {
    $argsList += "/win32icon:$iconPath"
}
$argsList += $srcFiles

Write-Host "Building TrayTemps.exe..." -ForegroundColor Cyan
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "TrayTemps compilation failed with exit code $LASTEXITCODE"
}
Write-Host "Built: $outExe" -ForegroundColor Green

if ($SkipInstaller) {
    return
}

# Read version from AppInfo.cs
$appInfoContent = Get-Content (Join-Path $root "src\AppInfo.cs") -Raw
$version = "1.1.1"
if ($appInfoContent -match 'Version\s*=\s*"([^"]+)"') {
    $version = $Matches[1]
}

$distDir = Join-Path $root "dist"
$stageDir = Join-Path $distDir "_portable"
$portableZip = Join-Path $distDir "TrayTemps-v$version-portable.zip"

if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
New-Item -ItemType Directory -Force -Path $stageDir, (Join-Path $stageDir "lib") | Out-Null

Copy-Item $outExe $stageDir -Force
Copy-Item (Join-Path $root "TrayTemps.exe.config") $stageDir -Force
if (Test-Path (Join-Path $root "LICENSE")) { Copy-Item (Join-Path $root "LICENSE") $stageDir -Force }
if (Test-Path (Join-Path $root "README.md")) { Copy-Item (Join-Path $root "README.md") $stageDir -Force }
Copy-Item (Join-Path $libDir "*.dll") (Join-Path $stageDir "lib") -Force

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $portableZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item $stageDir -Recurse -Force
Write-Host "Built portable zip: $portableZip" -ForegroundColor Green

# Build Inno Setup installer
$iscc = (Get-Command iscc -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    $iscc = Get-ChildItem `
        "$env:LOCALAPPDATA\Programs\Inno Setup*\ISCC.exe", `
        "${env:ProgramFiles(x86)}\Inno Setup*\ISCC.exe", `
        "$env:ProgramFiles\Inno Setup*\ISCC.exe" `
        -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
}

if (-not $iscc) {
    Write-Warning "Inno Setup (ISCC.exe) not found. Install JRSoftware.InnoSetup to build TrayTemps-Setup.exe."
    return
}

$issPath = Join-Path $root "installer\TrayTemps.iss"
Write-Host "Building Inno Setup installer..." -ForegroundColor Cyan
& $iscc "/DMyAppVersion=$version" $issPath
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE"
}

$setupExe = Join-Path $distDir "TrayTemps-Setup.exe"
$sizeMb = [math]::Round((Get-Item $setupExe).Length / 1MB, 2)
Write-Host "Built installer: $setupExe ($sizeMb MB)" -ForegroundColor Green
