# STICK LABS REVOLUTION

**Natives Windows Präzisionswerkzeug für Controller Telemetrie, 8000 Hz Polling Benchmarks, Antwortkurven, Aim Training, OBS Overlays und GameSir 8K Onboard Speicher.**

[![Release](https://img.shields.io/github/v/release/ademtasdemir-dev/stick-labs-revolution?style=flat-square&color=38BDF8)](https://github.com/ademtasdemir-dev/stick-labs-revolution/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0F172A?style=flat-square)](https://github.com/ademtasdemir-dev/stick-labs-revolution/releases/latest)
[![Stack](https://img.shields.io/badge/.NET%2010%20%2B%20WebView2-React%20%2B%20TS-10B981?style=flat-square)](#architektur)
[![License](https://img.shields.io/badge/License-MIT-9CA6B8?style=flat-square)](./LICENSE)

---

## Download (Windows 10 / 11 x64)

Das fertige, eigenständige Windows Setup (inklusive `.NET 10` Windows Desktop Runtime, Startmenü Eintrag, optionaler Desktop Verknüpfung und sauberem Uninstaller) steht direkt unter Releases bereit:

* **Installer:** [`StickLabsRevolution-Setup-x64-v1.0.0.exe`](https://github.com/ademtasdemir-dev/stick-labs-revolution/releases/download/v1.0.0/StickLabsRevolution-Setup-x64-v1.0.0.exe) (`43,91 MB`, Self Contained)
* **SHA 256:** `7CF40C86CFAF3EFE220D1B8D7C262BAD4F27D192ECF598594FE6E279957BFBF8`
* **Systemvoraussetzungen:** Windows 10 (ab 19041) oder Windows 11 (`x64`) mit vorinstallierter Microsoft Edge WebView2 Runtime. Keine Admin Rechte, keine virtuellen Eingabetreiber, kein Kontozwang.

---

## Kernfunktionen

### 1. Universal Engine (für jeden Windows Controller)
Funktioniert sofort mit GameSir, Razer Wolverine, Xbox, Sony DualSense, Flydigi und jedem XInput/HID Gamepad:
* **16 Bit Dual Stick Oszilloskop:** Echtzeit Rohwerte (`Win32 Raw Input` + `XInput 1.4`), Trigger Balken und Live Tastenmatrix.
* **Circularity & Drift Audit:** 72 Sektor 360 Grad Rundlaufmessung mit exaktem Fehlerwert in Prozent sowie automatischer Innentotzonen Empfehlung.
* **8000 Hz Polling & Jitter Benchmark:** Dedizierter High Priority Worker Thread mit allokationsfreier `QueryPerformanceCounter` Zeitstempelung (Ø/Min/Max Hz, Ø ms, 1% & 5% Ausreißer, Stabilitätsindex, Echtzeit Verlauf, Histogramm, CSV/JSON Export).
* **Kurven Studio:** Interaktiver High DPI Canvas2D Kurveneditor (kubisch monotone Fritsch Carlson Splines), Live Fadenkreuz, lineare Ghost Kurve und offline `SLR1:` Share Codes mit CRC16 Prüfsumme.
* **Präzisions Aim & Tracking Labor:** 3 Controller Tracking Drills (*Smooth Track*, *Reactive Strafe*, *Micro Flick*) mit objektiver Auswertung (*Time on Target %*, *Ø Fehler px*, *längster Hold*, *Slips/min*, *Overshoots*), direktem A/B Kurven Vergleich und CSV Export.
* **Profil Tresor & Diff:** Unbegrenzte lokale JSON Profile (atomar gespeichert unter `%APPDATA%\StickLabsRevolution\profiles\`) mit Parameter Vergleich.
* **OBS Overlay Studio:** Eingebetteter lokaler Loopback Server (`http://127.0.0.1:47890/overlay`, standardmäßig AUS) für transparente 60 FPS WebSocket Browser Source Overlays.
* **Optionaler Spiel Profil Wächter:** Standardmäßig **AUS** (`0,0 %` Hintergrundlast); erkennt bei Aktivierung konfigurierte Spieleprozesse, lädt das zugeordnete Profil und erfasst lokale Spielzeit.

### 2. GameSir 8K Onboard Hardware Adapter (`VID_3537`, 64 Byte `UsagePage 0xFFF0`)
* Direktes Lesen und Schreiben der Hardware Slots 1 bis 4 für unterstützte GameSir G7 Pro 8K PC Varianten (`PID 0x10B7`, `0x10B9`, `0x10C7`, `0x10C8`, `0x10C5`, `0x10C6`, `0x1032..0x1035`, `0x0913`, `0x0914`): Polling Rate (`250` bis `8000 Hz`), 16 Bit Totzonen, 5 Punkt Stickkurven und Stick Trajektorie.
* **Fail Closed Sicherheitskette:** Zwingendes Pre Write Rohdaten Backup unter `%APPDATA%\StickLabsRevolution\hardware_backups\`, 25 ms Paket Pacing, obligatorische Byte für Byte Rücklese Prüfung (**Verify after Write**) sowie automatischer Rollback bei jeder Abweichung. Fremdgeräte bleiben geschützt im Universal Modus.
* **Zero Footprint im Spiel:** Nach dem Speichern auf dem Controller kann die Anwendung vollständig geschlossen werden.

### 3. Studio Designsystem
* **Obsidian Instrument (Dark Mode)** & **Studio Alabaster (Light Mode)** mit WCAG AA/AAA Kontrasten.
* Vollständig zweisprachig (**Deutsch** & **Englisch** direkt umschaltbar).
* Visuelles Designboard im Repository: [`docs/04_UI_UX_Design_Showcase.html`](./docs/04_UI_UX_Design_Showcase.html).

---

## Architektur

```text
StickLabsRevolution/
├── docs/                       # Analyse, Produktkonzept, Designsystem, Architektur, QS Berichte
├── src/
│   ├── StickLabs.Core/         # Kurvenmathematik, QPC Benchmark, Circularity, AimLab, GameWatcher, Profil Tresor
│   ├── StickLabs.Hardware/     # Win32 Raw Input (WM_INPUT), XInput 1.4, HID Enumerator, Overlapped HID Transport
│   ├── StickLabs.Adapters/     # Modulares Hardware Adapter SDK + GameSir G7 Pro 8K Protokoll Codec
│   ├── StickLabs.OverlayServer/# Lokaler 127.0.0.1 HTTP + WebSocket Server für OBS Browser Sources
│   ├── StickLabs.Host/         # Nativer WPF + Microsoft Edge WebView2 Host mit IPC Bridge
│   └── StickLabs.UI/           # Vite + React 19 + TypeScript + High DPI Canvas2D Frontend
├── tests/
│   └── StickLabs.Core.Tests/   # Automatisierte xUnit Testsuite (9 Tests inkl. 8000 Hz & 64B HID Protokoll)
└── installer/                  # Inno Setup 6 Skript & Multi Resolution App Icon
```

---

## Selbst bauen & testen

Voraussetzungen: `.NET 10 SDK`, `Node.js` (ab v20), optional `Inno Setup 6` für die Setup EXE.

```powershell
# 1. Frontend bauen
cd src\StickLabs.UI
npm install
npm run build
cd ..\..

# 2. .NET 10 Solution bauen & Unit Tests ausführen
dotnet restore StickLabsRevolution.sln
dotnet build StickLabsRevolution.sln -c Release
dotnet test tests\StickLabs.Core.Tests\StickLabs.Core.Tests.csproj -c Release

# 3. Self Contained Publish & Windows Installer erzeugen
dotnet publish src\StickLabs.Host\StickLabs.Host.csproj -c Release -r win-x64 --self-contained true -o publish\win-x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\StickLabsRevolution.iss
```

---

## Lizenz & Hinweis

Veröffentlicht unter der [MIT Lizenz](./LICENSE). Dieses Projekt ist eine eigenständige Neuentwicklung und steht in keiner Verbindung zu GameSir, Flydigi, Microsoft oder anderen Hardwareherstellern.
