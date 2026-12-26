# Daru Launcher v1.2.2

A focused fork of [AMER](https://github.com/MorizBrasco/amer) tuned specifically for **4 GB & 6 GB VRAM GPUs** (plus optional **GTX Cards** support) — matte obsidian × warm amber original UI, 4 verified presets (`720p 2x` default, `720p 3x`, `936p 2x`, `936p 3x`), Rain Fix, Mods tab, real custom `WxH` resolution, and safe in-place auto-updates.

[![YouTube](https://img.shields.io/badge/YouTube-DEVZVAI-FF0000?logo=youtube&logoColor=white)](https://www.youtube.com/channel/UCBuFXUkmd3X1_6QJd4AQsmg)
[![Discord](https://img.shields.io/badge/Discord-Join%20Devuz-5865F2?logo=discord&logoColor=white)](https://discord.gg/YgZBDUe8v6)
[![Latest Release](https://img.shields.io/badge/Release-v1.2.2-F5A623?logo=github&logoColor=black)](https://github.com/devadobe11-pixel/daru-launcher/releases/latest)

> **Updating from v1.2.1 → v1.2.2?** **No need to compile shaders again** — `v1.2.2` reuses the exact same `v1.2.1` `bin\larp.exe`. Just click **Update** on the top banner, then click your **`4 GB`** preset card (`720p 2x` / `3x` / `936p 2x` / `3x`) once to apply **DLSS Preset `E` + `0.50`**.

> You must provide your own legally obtained game files. This repository does not distribute game files, proprietary assets, or third-party SDK binaries, and is not affiliated with the game publisher or NVIDIA.

## Highlights
- **One-click `4 GB` & `6 GB` VRAM presets** — tuned flicker-free settings (`1280×720`, Series S, DLSS Preset `K`, XeSS FG `2x`, Reflex `boost`, GI `medium`, `LARP_TIER_A_TUNE=1`) applied automatically to both launcher config and `settings.ini`.
- **Quick Start Guide popup** on first launch with a **"Don't show this guide again"** checkbox.
- **No stale shader imports** — old AMER cache import is removed so broken shaders can't hurt FPS. Pressing **PLAY** without compiled shaders warns you and lets you run **Fast Compile Shaders** or **Ignore & Play anyway**.
- **Setup tab** — Game Directory, High-Perf GPU assignment, Windows Pagefile guide (`50000–60000 MB` on SSD), Upscaler / Reflex DLL downloads, and **Import Saves (AMER / VODKA)** with automatic backup.
- **Optional GTX Cards tab & toggle** — default always launches `bin\larp.exe` (`Auto` never misroutes RTX/GTX 16xx into `larp-legacy.exe`). GTX 16xx / 10xx users can toggle **GTX** beside `4GB`/`6GB` or pick their exact GTX card + VRAM (`4 GB` / `6 GB` / `8 GB+`) in the **GTX Cards** tab below **Logs** to apply GTX/FSR settings with bundled `bin\legacy\larp-legacy.exe` + `meshemu`.
- **Daru update checker** — checks `devadobe11-pixel/daru-launcher` releases on GitHub (never pulls upstream AMER over your install, never overwrites saves/settings).
- **Linux runner** (`linux/daru.sh`) — Proton / Wine launcher with `4gb` and `6gb` presets.
- **Custom `larp.exe` fixes** — mouse hook `LIVE_US` raised (`100 ms → 350 ms`), minimized/zero client-rect cursor guard, PR `#46` map-cursor hide fix, PR `#24` root-constant fix, extra 16px-aligned low & 16:10 resolutions, and `RUNTIME_ONLY` warm-manifest keys for Daru's input/mouse env vars.

## Quick Start (Windows)
1. Extract the release zip to a folder on an **SSD** (e.g. `D:\DaruLauncher`).
2. Run `DaruLauncher.exe` and follow the Quick Start Guide popup. If Windows SmartScreen shows **"Windows protected your PC"**, click **More info → Run anyway** (the release binary is unsigned).
3. Open **Setup**:
   - Select your GTA VI game directory and assign High-Perf GPU.
   - Set Windows Pagefile to **50000–60000 MB on an SSD** (*View advanced system settings → Performance Settings → Advanced → Virtual Memory → Change*).
   - Download **DLSS / FSR / XeSS / Reflex** DLLs in **Setup** (not bundled in the public release zip).
   - Optionally import existing **AMER / VODKA** saves via **Setup → Import Saves...**.
4. Click **Apply 4 GB** or **Apply 6 GB**.
5. Click **Fast Compile Shaders** before your first launch (**~20–45 min once** depending on CPU/RAM/SSD; later launches load in seconds).

## Quick Start (Linux)
See [linux/README-LINUX.md](linux/README-LINUX.md).

## Included Golden Presets
Located in [`presets/golden-25fps/`](presets/golden-25fps/):
- `4gb-daru-config.ini` / `4gb-settings.ini`
- `6gb-daru-config.ini` / `6gb-settings.ini`

## Building
- **Launcher (`DaruLauncher.exe`)**: Windows PowerShell + .NET Framework 4.8: `./launcher/build-gui.ps1`
- **Engine (`bin\larp.exe`) + Linux bundle**: triggered automatically by [`.github/workflows/daru-release.yml`](.github/workflows/daru-release.yml) on `v*` tag pushes or manual `workflow_dispatch`.

## Credits & License
Forked from **AMER** by **Moriz Brasco** and contributors. See [CREDITS.md](CREDITS.md).
Licensed under **GPL-3.0-or-later** ([LICENSE](LICENSE)).

Third-party trademarks, product names, logos, and SDKs (including NVIDIA DLSS/Reflex, AMD FSR, and Intel XeSS) remain the property of their respective owners and are governed by their own licenses. This license does not replace or override third-party terms.

## Bug Reports
When reporting an issue, include the relevant log file from `logs/`, your Windows version, GPU model, and a short description. Do **not** upload game files or proprietary assets.
