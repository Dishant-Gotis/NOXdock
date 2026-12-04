<div align="center">

<img src="docs/media/banner.png" alt="NOXdock banner" width="100%" />

<br />

# NOXdock

**macOS Dynamic Island energy, built natively for Windows 10 & 11.**  
No Electron bloat. No paid paywall. Just a pitch-black pill at the top of your screen that actually stays out of your way.

<p>
  <a href="https://github.com/Dishant-Gotis/NOXdock/releases/latest">
    <img src="https://img.shields.io/badge/download-NOXdock(v0.1.4)--setup.exe-FF5A1F?style=for-the-badge&logo=windows&logoColor=white" alt="Download Installer" />
  </a>
  <img src="https://img.shields.io/badge/.NET-10_LTS-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Avalonia-12.2-8B44AC?style=for-the-badge" alt="Avalonia 12" />
  <img src="https://img.shields.io/badge/version-v0.1.4-18181B?style=for-the-badge" alt="v0.1.4" />
</p>

[Download Setup](#-install-takes-10-seconds) · [See It Move](#-demo) · [How It Works](#-the-3-notch-forms) · [Build From Source](#-build--run-from-source)

</div>

---

## Wait, why does this exist?

Windows top-center screen space is basically dead real estate — unless you're trying to click a Chrome tab and some random overlay blocks it.

NOXdock fixes both:
- When you're chilling, it sits at the top-center as a clean **Dynamic Island** showing your live Spotify/browser media, album art, and a real-time 30fps audio waveform.
- When your cursor gets close (say you're reaching for a browser tab underneath), it **instantly ducks** into a `140×7` mini strip and clips its own Win32 hit-test region so your clicks go straight through to whatever's behind it.
- Hover straight onto that top strip for ~240ms and it **morphs open** into a full `620×200` control center.

---

## 🎬 Demo

<div align="center">
  <img src="docs/media/demo.gif" alt="NOXdock Dynamic Island demo" width="100%" />
</div>

---

## 🧠 The 3 Notch Forms

| Form | Size | When it happens | What it does |
| :--- | :--- | :--- | :--- |
| **1st — Tucked Strip** | `140 × 7` | Cursor moves near the top-center | Ducks out of the way + sets a native Win32 `SetWindowRgn` so tabs/buttons underneath stay 100% clickable. |
| **2nd — Compact Pill** | `220 × 36` *(or `268 × 36` media / `300 × 36` live AI)* | Default idle / active state | Shows NOXdock's twin eyes, live AI thinking/working badge (`Antigravity`, `Claude`, `Codex`), or album art + 6-bar Core Audio waveform. |
| **3rd — Control Center** | `620 × 200` | Hover onto the top strip (`240ms` dwell) or click | Smooth `460ms` cubic-bezier morph into the full dashboard with 12+ interactive modules. |

---

## ✨ What's actually inside (right now, in `v0.1.4`)

- **Obsidian Slate Theme & Streamlined Settings** — Crisp `#0A0B0E` / `#13151B` monochrome desktop aesthetic with `1px` hairline borders, `#5E6AD2` restrained accents, and a focused 6-item sidebar (`Home`, `Connections`, `Modules`, `Island`, `General`, `Diagnostics`).
- **In-App Auto-Updater & Cache Cleanup** — Checks GitHub Releases directly inside NOXdock (Notch top bar, Settings Home/News, System Tray), launches `--update` seamlessly, and auto-deletes downloaded setup files after upgrade.
- **Two-Way AI Agent Handshake (`--hook` / `--mcp`)** — Current-user Named Pipe bridge for Antigravity, Claude Code, and Codex CLI with inline **Approve / Deny / Reply** and `"ask"` fail-safe fallback.
- **Cursor-Tracking Robo Eyes** — The twin notch eyes smoothly follow your cursor across the screen.

- **Windows Notification Alerts** — Surfaces live Windows toast notifications (`UserNotificationListener`) as non-focus-stealing notch Peek banners and an interactive Alerts feed with Dismiss & Clear All.
- **Universal Call Control** — Detects active voice/video calls (WhatsApp, Discord, Teams, Zoom, browser calls) via Core Audio sessions and lets you **Mute/Unmute mic**, **Deafen**, **Open app**, or **End call** straight from the notch.

- **Live Windows Media (GSMTC)** — Hooks directly into `GlobalSystemMediaTransportControlsSessionManager` so Spotify, Chrome, Edge, YouTube, etc. show up automatically with album art, timeline, and Play / Pause / Next / Prev controls.
- **Real-Time Audio Waveform** — Samples Windows master & stereo peak levels via Core Audio `IAudioMeterInformation` COM at ~30fps. Not a fake CSS loop.
- **Built-in Micro-Modules** — Home overview, Music player, Focus timer (`0–60` min clickable ruler), Modes (`Work`, `Study`, `Sleep`, `Game`), File Tray (drag-in, drag-out to Explorer, click-to-open), Clips (clipboard capture/copy), Note (`[ ]` auto-checklist), Agenda (Day/Month + quick event add), Chat, Mail, Claude dev card, All Apps launcher, and Quick Menu (`•••`).
- **Global Hotkeys, Game Mode & Single-Instance** — Native Win32 `RegisterHotKey` (`Ctrl + Alt + T` toggle, `Ctrl + Alt + H` tuck), fullscreen Game Mode auto-hide, display-change recovery, reduced-motion toggle, and a `Mutex` + Named Pipe single-instance guard.
- **Dark Settings App & Atomic Persistence** — Separate settings window (`--settings` or via System Tray) with section search, Attached/Floating styles, Compact/Normal/Large sizing, transparency slider, module toggles, and crash-safe atomic JSON persistence (`%LocalAppData%\NOXdock\settings.json` & `state.json`).
- **Proper Installer + Uninstaller** — Single self-contained `NOXdock(v0.1.4)-setup.exe` (no extra .NET runtime install needed), Start Menu & Desktop shortcuts, optional launch on startup, and a clean Uninstall wizard that asks whether to **keep your saved settings** or **nuke everything**.

---

## 📦 Install (takes 10 seconds)

1. Grab **`NOXdock(v0.1.4)-setup.exe`** from the [**Latest GitHub Release**](https://github.com/Dishant-Gotis/NOXdock/releases/latest).
2. Run it — pick your install folder, shortcuts, and whether you want it on Windows startup.
3. Done. Look at the top-center of your screen (and check your system tray if you want Settings).

> **To uninstall later:** Open Windows **Settings → Apps → Installed apps → NOXdock → Uninstall**. You'll get a choice to keep your settings or delete all data.

---

## 🛠️ Tech Stack (zero Electron)

| Layer | What we're using |
| :--- | :--- |
| **Runtime** | `.NET 10` (`net10.0-windows10.0.19041.0`) + `C# 14` |
| **UI** | `Avalonia 12.2.0` (compiled bindings, Fluent dark theme) |
| **MVVM & DI** | `CommunityToolkit.Mvvm 8.4.2` + `Microsoft.Extensions.Hosting` |
| **Windows Native** | `[LibraryImport]` Win32 (`WS_EX_TRANSPARENT`, `SetWindowRgn`, `GetCursorPos`), WinRT GSMTC, Core Audio COM |
| **Tests** | `xUnit v3` + `Avalonia.Headless.XUnit` |

---

## 🗂️ Repo Layout

```text
NOXdock/
├── src/
│   ├── NOXdock.Core/              # Pure domain models, shell states & platform abstractions
│   ├── NOXdock.Infrastructure/    # Shared services & DI wiring
│   ├── NOXdock.Platform.Windows/  # Win32 click-through/region, GSMTC media, Core Audio meter
│   ├── NOXdock.App/               # Avalonia Dynamic Island UI, Settings window & System Tray
│   └── NOXdock.Installer/         # Self-contained Setup + Uninstall wizard
├── tests/                         # Unit + Avalonia Headless UI tests across all layers
├── docs/media/                    # README banner & demo GIF
└── .github/workflows/             # CI (format, build, test) + automated Release pipeline
```

---

## 🧑‍💻 Build & Run From Source

**Prerequisites:** Windows 10/11 (x64) + [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`10.0.403`+ per `global.json`).

```powershell
# Clone
git clone https://github.com/Dishant-Gotis/NOXdock.git
cd NOXdock

# Restore locked dependencies
dotnet restore NOXdock.slnx --locked-mode

# Verify formatting + build + run all tests
dotnet format NOXdock.slnx --no-restore --verify-no-changes --verbosity quiet
dotnet build NOXdock.slnx -c Release --no-restore
dotnet test --solution NOXdock.slnx -c Release --no-build --output Normal

# Launch the Dynamic Island
dotnet run --project src\NOXdock.App\NOXdock.App.csproj -c Release
```

<details>
<summary>Want to build <code>NOXdock-setup.exe</code> locally too?</summary>

```powershell
# 1. Publish the app payload
dotnet publish src\NOXdock.App\NOXdock.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:RestoreLockedMode=false -o "artifacts\publish-app"
Copy-Item -Force "src\NOXdock.App\Assets\noxdock.ico" "artifacts\publish-app\noxdock.ico"
New-Item -ItemType Directory -Force -Path "src\NOXdock.Installer\Payload" | Out-Null
Compress-Archive -Path "artifacts\publish-app\*" -DestinationPath "src\NOXdock.Installer\Payload\NOXdockPayload.zip" -CompressionLevel Optimal -Force

# 2. Publish the single-file installer to release\NOXdock-setup.exe
dotnet publish src\NOXdock.Installer\NOXdock.Installer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:RestoreLockedMode=false -o "release"
```

</details>

---

## 🗺️ What's Next

- Global hotkey (`RegisterHotKey`) to toggle the island from anywhere
- In-app update checker so you don't have to manually grab new setups
- Two-way AI coding agent bridge (live status + inline Approve/Deny for Claude Code / Antigravity / Codex)
