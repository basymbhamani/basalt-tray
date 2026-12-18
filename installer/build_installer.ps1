# Builds self-contained BasaltTray-Setup.exe using built-in .NET Framework 4.x csc.exe
param(
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
$InstallerDir = $PSScriptRoot
$RepoRoot = Split-Path -Parent $InstallerDir
if (-not $OutDir) { $OutDir = Join-Path $RepoRoot "dist" }
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

$StageDir = Join-Path $InstallerDir "_stage"
$PayloadZip = Join-Path $InstallerDir "payload.zip"
if (Test-Path $StageDir) { Remove-Item $StageDir -Recurse -Force }
if (Test-Path $PayloadZip) { Remove-Item $PayloadZip -Force }
New-Item -ItemType Directory -Path $StageDir -Force | Out-Null

$AppFiles = @(
    "BasaltTray.ps1",
    "BasaltTray.vbs",
    "basalt.ico",
    "basalt_config.example.json",
    "install-shortcut.ps1"
)
foreach ($f in $AppFiles) {
    $src = Join-Path $RepoRoot $f
    if (-not (Test-Path $src)) { throw "Missing required file: $src" }
    Copy-Item $src (Join-Path $StageDir $f) -Force
}

Compress-Archive -Path "$StageDir\*" -DestinationPath $PayloadZip -CompressionLevel Optimal

$Csc = Get-ChildItem "$env:WINDIR\Microsoft.NET\Framework64" -Filter "csc.exe" -Recurse -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending |
    Select-Object -First 1
if (-not $Csc) { throw "Could not find .NET Framework csc.exe compiler." }

$OutExe = Join-Path $OutDir "BasaltTray-Setup.exe"
$Icon = Join-Path $RepoRoot "basalt.ico"
$SrcCs = Join-Path $InstallerDir "BasaltSetup.cs"

$CscArgs = @(
    "/nologo",
    "/optimize+",
    "/platform:anycpu",
    "/target:winexe",
    "/win32icon:$Icon",
    "/r:System.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.IO.Compression.dll",
    "/r:System.IO.Compression.FileSystem.dll",
    "/r:Microsoft.CSharp.dll",
    "/resource:$PayloadZip,BasaltSetup.payload.zip",
    "/out:$OutExe",
    $SrcCs
)

Write-Host "Compiling $OutExe..." -ForegroundColor Cyan
& $Csc.FullName @CscArgs
if ($LASTEXITCODE -ne 0) { throw "csc.exe failed with exit code $LASTEXITCODE" }

Remove-Item $StageDir -Recurse -Force
Remove-Item $PayloadZip -Force

$sizeKb = [math]::Round((Get-Item $OutExe).Length / 1KB, 1)
Write-Host "Built $OutExe ($sizeKb KB)" -ForegroundColor Green
