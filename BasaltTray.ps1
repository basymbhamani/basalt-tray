Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

# Single-instance guard so clicking the shortcut twice opens the Web UI instead of spawning duplicates
$createdNew = $false
$mutex = New-Object System.Threading.Mutex($true, "Local\BasaltTraySingleton", [ref]$createdNew)
if (-not $createdNew) {
    Start-Process "http://127.0.0.1:8080/"
    exit 0
}

$BasaltDir  = if ($env:BASALT_DIR) { $env:BASALT_DIR } else { Join-Path $env:USERPROFILE "basalt" }
$BasaltExe  = Join-Path $BasaltDir "bin\basalt.exe"
$ConfigPath = if ($env:BASALT_CONFIG) { $env:BASALT_CONFIG } else { Join-Path $PSScriptRoot "basalt_config.json" }
$IcoPath    = Join-Path $PSScriptRoot "basalt.ico"
$LogOut     = Join-Path $PSScriptRoot "basalt.stdout.log"
$LogErr     = Join-Path $PSScriptRoot "basalt.stderr.log"

$HostAddr   = "127.0.0.1"
$Port       = 8080
$ConfigModels = @()

if (Test-Path $ConfigPath) {
    try {
        $cfgObj = Get-Content -Path $ConfigPath -Raw | ConvertFrom-Json
        if ($cfgObj.server -and $cfgObj.server.host) { $HostAddr = $cfgObj.server.host }
        if ($cfgObj.server -and $cfgObj.server.port) { $Port = [int]$cfgObj.server.port }
        if ($cfgObj.models) {
            foreach ($m in $cfgObj.models) {
                if ($m.alias) { $ConfigModels += [string]$m.alias }
            }
        }
    } catch {}
}

$BaseUrl = "http://${HostAddr}:${Port}"
$script:BasaltProc = $null
$script:LastLoadedModel = $null
$script:SwitchJob = $null
$script:ModelMenuItems = @{}

function Stop-BasaltServer {
    if ($script:BasaltProc -and -not $script:BasaltProc.HasExited) {
        try { & taskkill.exe /PID $script:BasaltProc.Id /T /F 2>$null | Out-Null } catch {}
    }
    Get-Process -Name "basalt" -ErrorAction SilentlyContinue | ForEach-Object {
        try { & taskkill.exe /PID $_.Id /T /F 2>$null | Out-Null } catch {}
    }
    try {
        Get-CimInstance Win32_Process -Filter "Name='python.exe'" | Where-Object {
            $_.CommandLine -and ($_.CommandLine -like "*\basalt\serve\*" -or $_.CommandLine -like "*basalt_config.json*")
        } | ForEach-Object {
            & taskkill.exe /PID $_.ProcessId /T /F 2>$null | Out-Null
        }
    } catch {}
    $script:BasaltProc = $null
    $script:LastLoadedModel = $null
}

function Get-BasaltHealth {
    try {
        return Invoke-RestMethod -Uri "$BaseUrl/health" -TimeoutSec 1 -ErrorAction Stop
    } catch {
        return $null
    }
}

function Get-BasaltModels {
    try {
        $res = Invoke-RestMethod -Uri "$BaseUrl/v1/models" -TimeoutSec 1 -ErrorAction Stop
        return $res.data
    } catch {
        return $null
    }
}

function Start-BasaltServer {
    $existing = Get-BasaltHealth
    if ($existing) {
        if ($existing.loaded -and $existing.model) { $script:LastLoadedModel = $existing.model }
        return
    }
    $existingProc = Get-Process -Name "basalt" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($existingProc) {
        $script:BasaltProc = $existingProc
        return
    }
    if (-not (Test-Path $BasaltExe)) {
        $notifyIcon.ShowBalloonTip(4000, "Basalt Not Found", "Expected basalt.exe at $BasaltExe", [System.Windows.Forms.ToolTipIcon]::Warning)
        return
    }
    if (-not (Test-Path $ConfigPath)) {
        $notifyIcon.ShowBalloonTip(4000, "Config Missing", "Create basalt_config.json next to BasaltTray.ps1", [System.Windows.Forms.ToolTipIcon]::Warning)
        return
    }
    $script:LastLoadedModel = $null
    $script:BasaltProc = Start-Process -FilePath $BasaltExe `
        -ArgumentList @("serve", "--config", "`"$ConfigPath`"") `
        -WorkingDirectory $BasaltDir `
        -RedirectStandardOutput $LogOut `
        -RedirectStandardError $LogErr `
        -WindowStyle Hidden `
        -PassThru
}

function Request-ModelAction([string]$Endpoint, [string]$ModelId, [string]$NoticeTitle, [string]$NoticeText) {
    if ($script:SwitchJob) {
        try { Remove-Job $script:SwitchJob -Force -ErrorAction SilentlyContinue } catch {}
        $script:SwitchJob = $null
    }
    if ($Endpoint -eq "/v1/load" -and -not (Get-BasaltHealth)) {
        Start-BasaltServer
    }
    $notifyIcon.ShowBalloonTip(2500, $NoticeTitle, $NoticeText, [System.Windows.Forms.ToolTipIcon]::Info)
    $body = if ($ModelId) { "{`"model`":`"$ModelId`"}" } else { "{}" }
    $script:SwitchJob = Start-Job -ScriptBlock {
        param($base, $ep, $b)
        for ($i = 0; $i -lt 30; $i++) {
            try {
                $null = Invoke-RestMethod -Uri "$base/health" -TimeoutSec 1 -ErrorAction Stop
                break
            } catch { Start-Sleep -Seconds 1 }
        }
        try {
            Invoke-RestMethod -Uri ($base + $ep) -Method Post -ContentType "application/json" -Body $b -TimeoutSec 180
        } catch {
            $_.Exception.Message
        }
    } -ArgumentList $BaseUrl, $Endpoint, $body
}

# Build System Tray icon & menu
$notifyIcon = New-Object System.Windows.Forms.NotifyIcon
if (Test-Path $IcoPath) {
    $notifyIcon.Icon = New-Object System.Drawing.Icon($IcoPath)
} else {
    $notifyIcon.Icon = [System.Drawing.SystemIcons]::Application
}
$notifyIcon.Text = "Basalt - Starting..."
$notifyIcon.Visible = $true

$menu = New-Object System.Windows.Forms.ContextMenuStrip

$statusItem = New-Object System.Windows.Forms.ToolStripMenuItem("Status: Starting...")
$statusItem.Enabled = $false
$menu.Items.Add($statusItem) | Out-Null
$menu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator)) | Out-Null

$modelsHeader = New-Object System.Windows.Forms.ToolStripMenuItem("Active Model (1 at a time):")
$modelsHeader.Enabled = $false
$menu.Items.Add($modelsHeader) | Out-Null

function Add-ModelMenuItem([string]$ModelAlias) {
    if ($script:ModelMenuItems.ContainsKey($ModelAlias)) { return }
    $item = New-Object System.Windows.Forms.ToolStripMenuItem($ModelAlias)
    $item.Tag = $ModelAlias
    $item.Add_Click({
        param($sender, $e)
        if ($sender.Checked) { return }
        $mid = [string]$sender.Tag
        $statusItem.Text = "Switching -> $mid..."
        $tip = "Basalt - Switching to $mid..."
        $notifyIcon.Text = $tip.Substring(0, [Math]::Min(63, $tip.Length))
        Request-ModelAction "/v1/load" $mid "Switching Model" "Unloading current model and loading $mid..."
    })
    $insertIdx = $menu.Items.IndexOf($unloadItem)
    if ($insertIdx -ge 0) {
        $menu.Items.Insert($insertIdx, $item)
    } else {
        $menu.Items.Add($item) | Out-Null
    }
    $script:ModelMenuItems[$ModelAlias] = $item
}

$unloadItem = New-Object System.Windows.Forms.ToolStripMenuItem("Unload Model (Free VRAM)")
$unloadItem.Add_Click({
    $statusItem.Text = "Unloading model..."
    Request-ModelAction "/v1/unload" "" "Basalt" "Unloading active model to free GPU VRAM..."
})
$menu.Items.Add($unloadItem) | Out-Null

foreach ($alias in $ConfigModels) {
    Add-ModelMenuItem $alias
}

$menu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator)) | Out-Null

$openUiItem = New-Object System.Windows.Forms.ToolStripMenuItem("Open Web UI ($BaseUrl)")
$openUiItem.Add_Click({ Start-Process "$BaseUrl/" })
$menu.Items.Add($openUiItem) | Out-Null

$viewLogItem = New-Object System.Windows.Forms.ToolStripMenuItem("View Server Log")
$viewLogItem.Add_Click({
    if (Test-Path $LogOut) { Start-Process notepad.exe $LogOut }
    elseif (Test-Path $LogErr) { Start-Process notepad.exe $LogErr }
})
$menu.Items.Add($viewLogItem) | Out-Null

$restartItem = New-Object System.Windows.Forms.ToolStripMenuItem("Restart Server")
$restartItem.Add_Click({
    $statusItem.Text = "Status: Restarting..."
    $notifyIcon.Text = "Basalt - Restarting..."
    Stop-BasaltServer
    Start-Sleep -Milliseconds 600
    Start-BasaltServer
})
$menu.Items.Add($restartItem) | Out-Null

$menu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator)) | Out-Null

$exitItem = New-Object System.Windows.Forms.ToolStripMenuItem("Stop Server && Exit")
$exitItem.Add_Click({
    $timer.Stop()
    $notifyIcon.Visible = $false
    Stop-BasaltServer
    $notifyIcon.Dispose()
    [System.Windows.Forms.Application]::Exit()
})
$menu.Items.Add($exitItem) | Out-Null

$notifyIcon.ContextMenuStrip = $menu
$notifyIcon.Add_DoubleClick({ Start-Process "$BaseUrl/" })

Start-BasaltServer
$notifyIcon.ShowBalloonTip(2500, "Basalt Tray", "Basalt server active on $BaseUrl", [System.Windows.Forms.ToolTipIcon]::Info)

# Poll /health & /v1/models every 3s to keep status and model checkmarks in sync
$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 3000
$timer.Add_Tick({
    if ($script:SwitchJob -and $script:SwitchJob.State -ne "Running") {
        try { Remove-Job $script:SwitchJob -Force -ErrorAction SilentlyContinue } catch {}
        $script:SwitchJob = $null
    }

    $h = Get-BasaltHealth
    $models = if ($h) { Get-BasaltModels } else { $null }

    foreach ($k in $script:ModelMenuItems.Keys) {
        $script:ModelMenuItems[$k].Checked = $false
    }

    $loadedName = $null
    $availableIds = @{}
    if ($models) {
        foreach ($m in $models) {
            $mid = [string]$m.id
            if (-not $mid) { continue }
            $availableIds[$mid] = $true
            if (-not $script:ModelMenuItems.ContainsKey($mid)) {
                Add-ModelMenuItem $mid
            }
            $st = if ($m.status) { $m.status.value } else { "" }
            if ($st -eq "loaded") {
                $script:ModelMenuItems[$mid].Checked = $true
                $loadedName = $mid
            }
        }
    }
    foreach ($k in $script:ModelMenuItems.Keys) {
        $script:ModelMenuItems[$k].Enabled = $availableIds.ContainsKey($k) -or (-not $h)
    }
    $unloadItem.Enabled = [bool]$loadedName

    if ($h -and $h.loaded) {
        $mName = if ($loadedName) { $loadedName } elseif ($h.model) { $h.model } else { "model" }
        $statusItem.Text = "Running: $mName (Ready)"
        $tip = "Basalt: $mName (Ready)"
        $notifyIcon.Text = $tip.Substring(0, [Math]::Min(63, $tip.Length))
        if ($script:LastLoadedModel -ne $mName) {
            $script:LastLoadedModel = $mName
            $notifyIcon.ShowBalloonTip(3000, "Basalt Ready", "$mName is loaded on $BaseUrl", [System.Windows.Forms.ToolTipIcon]::Info)
        }
    } elseif ($h -and $h.loading) {
        $pct = if ($null -ne $h.percent) { " ($($h.percent)%)" } else { "" }
        $mName = if ($h.model) { " $($h.model)" } else { "" }
        $statusItem.Text = "Loading$mName$pct..."
        $tip = "Basalt - Loading$mName$pct..."
        $notifyIcon.Text = $tip.Substring(0, [Math]::Min(63, $tip.Length))
    } elseif ($h) {
        $statusItem.Text = "Idle: No model loaded (VRAM free)"
        $notifyIcon.Text = "Basalt - Idle (VRAM free)"
        $script:LastLoadedModel = $null
    } else {
        $running = Get-Process -Name "basalt" -ErrorAction SilentlyContinue
        if ($running) {
            $statusItem.Text = "Status: Starting..."
            $notifyIcon.Text = "Basalt - Starting..."
        } else {
            $statusItem.Text = "Status: Stopped"
            $notifyIcon.Text = "Basalt - Stopped"
            $script:LastLoadedModel = $null
        }
    }
})
$timer.Start()

try {
    [System.Windows.Forms.Application]::Run()
} finally {
    $timer.Dispose()
    if ($script:SwitchJob) { try { Stop-Job $script:SwitchJob -ErrorAction SilentlyContinue; Remove-Job $script:SwitchJob -Force -ErrorAction SilentlyContinue } catch {} }
    if ($notifyIcon) { $notifyIcon.Visible = $false; $notifyIcon.Dispose() }
    if ($mutex) { try { $mutex.ReleaseMutex() } catch {}; $mutex.Dispose() }
}
