# Creates a Windows Start Menu shortcut for silent Basalt Tray launch (pin to Taskbar from Start Menu)
$ErrorActionPreference = "Stop"
$AppDir = $PSScriptRoot
$StartMenu = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$ShortcutPath = Join-Path $StartMenu "Basalt Tray.lnk"

$ws = New-Object -ComObject WScript.Shell
$sc = $ws.CreateShortcut($ShortcutPath)
$sc.TargetPath = Join-Path $AppDir "BasaltTray.vbs"
$sc.WorkingDirectory = $AppDir
$sc.IconLocation = (Join-Path $AppDir "basalt.ico") + ",0"
$sc.Description = "Basalt Local LLM Server (System Tray)"
$sc.Save()

Write-Host "Created Start Menu shortcut: $ShortcutPath" -ForegroundColor Green
Write-Host "You can search 'Basalt Tray' in Start and pin it to your Taskbar." -ForegroundColor Cyan
