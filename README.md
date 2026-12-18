# Basalt Tray

A zero-dependency Windows System Tray controller for **Basalt** local LLM servers (`basalt serve`) — launch silently with no terminal window, hot-swap between multiple `.basalt` models (enforcing 1 active model in VRAM at a time), unload VRAM on demand, and monitor live loading progress from your tray.

## Features

- **Zero Terminal Window:** Launches silently via `BasaltTray.vbs` and lives cleanly in the Windows System Tray.
- **Dynamic Single-Active Model Picker:** Automatically reads every model alias from your `basalt_config.json` (and `/v1/models`) so you can click to hot-swap models cleanly via `/v1/load` without ever double-loading VRAM (`max-loaded-models: 1`).
- **One-Click VRAM Unload:** Free 100% of GPU VRAM instantly via `/v1/unload` while keeping the tray ready.
- **Live Health & Loading Progress:** Polls `/health` every 3 seconds, shows loading percentage in the tray tooltip/menu, and displays a notification when your model is ready.
- **Single-Instance Guard:** Clicking the shortcut when already running opens the Basalt Web UI (`http://127.0.0.1:8080/`) instead of spawning duplicates.
- **Quick Controls:** Double-click to open Web UI, view server logs, restart server, or stop & exit cleanly (terminates child `basalt` processes).

## Quick Start (Windows 10 / 11 — x64 & ARM64)

### Option 1: Universal Installer EXE (Recommended)
1. Download **`BasaltTray-Setup.exe`** from the [latest release](https://github.com/basymbhamani/basalt-tray/releases/latest) (universal **x64 & ARM64** build, no Python required).
2. Open your install folder (`%LOCALAPPDATA%\BasaltTray` by default) and edit `basalt_config.json` with paths to your `.basalt` model files.
3. Launch **Basalt Tray** from your Start Menu (or pin it to your Taskbar).

### Option 2: From Source / Zip
1. Install **Basalt** to `%USERPROFILE%\basalt` (or set `$env:BASALT_DIR` if installed elsewhere).
2. Clone this repo (or extract the release zip) and copy `basalt_config.example.json` to `basalt_config.json`, updating the paths to your `.basalt` model files.
3. *(Optional)* Create a Start Menu shortcut you can pin to your Taskbar:
   ```powershell
   .\install-shortcut.ps1
   ```
4. Double-click `BasaltTray.vbs` (or launch **Basalt Tray** from the Start Menu).

## Environment Overrides

- `BASALT_DIR` — Path to your Basalt installation folder (defaults to `%USERPROFILE%\basalt`).
- `BASALT_CONFIG` — Path to your `basalt_config.json` (defaults to `basalt_config.json` next to `BasaltTray.ps1`).

## License

MIT
