# 05 | Technische Architektur: STICK LABS REVOLUTION

**Projekt:** STICK LABS REVOLUTION  
**Zielplattform:** Windows 10 (ab 19041) & Windows 11 (`x64`)  
**Architekturstil:** Modulare Clean Architecture mit nativem Windows Backend und WebView2 Präsentationsschicht

---

## 1. Fundierter Technologievergleich (keine Trendentscheidung)

Die Wahl des Technologie Stacks orientiert sich ausschließlich an den messbaren Anforderungen dieses Produkts: **Sub Mikrosekunden Genauigkeit bei 8000 Hz Polling**, **minimaler Speicherbedarf**, **erstklassige Windows Integration**, **Studio UI Qualität** sowie **gemeinsame Render Engine für App und OBS Browser Source**.

| Kriterium | Option A: Electron (wie Stick Labs 3.8.0.0) | Option B: Tauri 2 (Rust + WebView2) | Option C: .NET 10 (C#) + WebView2 Hybrid *(Empfehlung)* | Option D: Reines WPF / WinUI 3 (XAML) |
| :--- | :--- | :--- | :--- | :--- |
| **Installationsgröße** | ~285 bis 300 MB (gebündeltes Chromium) | ~12 bis 20 MB (System WebView2) | **~18 bis 38 MB** (System WebView2, Self Contained oder Framework Dependent) | ~35 bis 65 MB |
| **RAM Verbrauch (Leerlauf)** | ~220 bis 380 MB | ~45 bis 80 MB | **~55 bis 95 MB** | ~45 bis 75 MB |
| **8000 Hz Raw Input / HID Präzision** | Mittel (JS Event Loop, GC Jitter, `node-hid` Overhead) | Sehr hoch (native Win32/HID Threads) | **Sehr hoch** (nativer High Priority Thread, `Span<T>`, `stackalloc`, `QueryPerformanceCounter`, Null GC Allokationen im Hot Path) | Sehr hoch |
| **Windows Native APIs** | Nur über C++ Addons oder Hilfsprogramme (`GipHelper.exe`) | Gut via `windows-rs` Crates | **First Class** (direktes P/Invoke für `user32.dll`, `hid.dll`, `setupapi.dll`, `xinput1_4.dll` sowie WinRT `Windows.Gaming.Input` ohne Fremdprozess) | First Class |
| **UI Qualität & OBS Overlay Synergie** | Sehr gut (HTML/Canvas) | Sehr gut (HTML/Canvas) | **Exzellent** (React + TypeScript + High DPI Canvas2D für Desktop App **und** 1:1 identisch für den lokalen OBS Browser Source Server) | Gut, aber für OBS Browser Source wäre ein zweiter Web Stack nötig |
| **Wartbarkeit & Build System lokal** | Node.js vorhanden | Rust Toolchain (`rustc`/`cargo`) **nicht** installiert | **.NET 10 SDK (`10.0.404`), Node.js und WebView2 Runtime (`158.0`) bereits lokal installiert** | .NET 10 SDK vorhanden |

### Architekturentscheidung (ADR 001)

**Gewählte Architektur: Option C – .NET 10 (C#) Native Core + Microsoft Edge WebView2 Host + TypeScript/React/Canvas2D Frontend.**

*Hinweis:* Tauri 2 (Option B) ist technisch ebenfalls stark und bleibt eine valide Alternative, erfordert aber zusätzliche Rust/MSVC Toolchain Pflege ohne funktionalen Vorteil gegenüber .NET 10 bei WinRT `Windows.Gaming.Input`, Win32 Interop und lokalem Kestrel Overlay Server.

---

## 2. Systemarchitektur im Überblick

```
┌─────────────────────────────────────────────────────────────────────────┐
│                    STICK LABS REVOLUTION (Windows x64)                  │
├─────────────────────────────────────────────────────────────────────────┤
│  PRÄSENTATIONSSCHICHT                                                   │
│  ┌───────────────────────────────────┐  ┌─────────────────────────────┐ │
│  │ Native Windows Host (WPF/Win32)   │  │ Embedded OBS Overlay Server │ │
│  │ • Dark Titlebar / DWM Integration │  │ • 127.0.0.1:47890 (opt.)    │ │
│  │ • Microsoft Edge WebView2 Host    │  │ • WebSocket Live Telemetry  │ │
│  │ • React + TypeScript + Canvas2D   │  │ • Identische SVG/Canvas UI  │ │
│  └───────────────┬───────────────────┘  └──────────────┬──────────────┘ │
│                  │ Strukturierte IPC Bridge            │ RingBuffer     │
│                  │ (JSON Commands + Binary Telemetry)  │ Snapshot       │
├──────────────────▼─────────────────────────────────────▼────────────────┤
│  APPLIKATIONSSCHICHT (C# .NET 10 Core Services)                         │
│  • TelemetryAggregatorService (Lock Free RingBuffer, 60 bis 240 FPS UI) │
│  • PollingBenchmarkEngine (QPC Intervallstatistik, 1% / 5% Perzentile)  │
│  • CurveMathEngine (Kubische Splines, Deadzone Mapping, Share Codec)    │
│  • ProfileVaultService (JSON Schema, Pre Write Backup, Diff, Rollback)  │
│  • GameWatcherService (Optional, Standard AUS, 0 % Last im Spiel)       │
├─────────────────────────────────────────────────────────────────────────┤
│  HARDWARE ABSTRAKTIONSSCHICHT (HAL & Modulares Adapter SDK)             │
│  ┌──────────────────────────────┐  ┌──────────────────────────────────┐ │
│  │ Universal Input Engine       │  │ IControllerHardwareAdapter       │ │
│  │ • Win32 Raw Input (WM_INPUT) │  │ • GameSirHidAdapter (VID 0x3537) │ │
│  │ • XInput 1.4 Fallback        │  │ • Erweiterbar für weitere Pads   │ │
│  │ • WinRT Windows.Gaming.Input │  │ • Strikte Capability Matrix      │ │
│  │ • Dedizierter QPC Thread     │  │ • Verify after Write Prüfsumme   │ │
│  └──────────────────────────────┘  └──────────────────────────────────┘ │
└─────────────────────────────────────────────────────────────────────────┘
```

---

## 3. Geplante Verzeichnis und Modulstruktur

Die gesamte Entwicklung erfolgt isoliert im Projektverzeichnis `C:\Users\AdemTasdemir\Documents\Projekte\StickLabsRevolution`:

```text
StickLabsRevolution/
├── docs/                          # Analyse, Produktkonzept, Designsystem, Architektur, Roadmap
├── src/
│   ├── StickLabs.Host/            # Native Windows Shell, WebView2 Host, Tray, IPC Router
│   ├── StickLabs.Core/            # Domänenmodelle, Kurvenmathematik, Benchmark Engine, Profil Tresor
│   ├── StickLabs.Hardware/        # Win32 Raw Input, HID/SetupAPI, XInput, QPC Worker Thread
│   ├── StickLabs.Adapters/        # Modulare Hardware Adapter (z. B. GameSir VID 0x3537)
│   ├── StickLabs.OverlayServer/   # Eingebetteter lokaler HTTP/WebSocket Server für OBS
│   └── StickLabs.UI/              # Vite + React + TypeScript + Canvas2D Designsystem & Ansichten
├── tests/
│   ├── StickLabs.Core.Tests/      # Unit Tests (Kurven, Share Codes, Perzentile, Schema, Diff)
│   ├── StickLabs.Hardware.Tests/  # Mock HID Pakettests, RingBuffer Belastungstests (8000 Hz)
│   └── StickLabs.UI.Tests/        # Komponenten und E2E UI Tests
├── installer/                     # Inno Setup Skript (.iss), Icons, Lizenz, Build Pipeline
└── backups/                       # Automatische, datierte Sicherungsstände vor großen Schritten
```

---

## 4. Performance und Ressourcenbudget

Jede Version wird gegen feste, messbare Zielwerte geprüft:

| Metrik | Zielwert STICK LABS REVOLUTION | Vergleich Stick Labs 3.8.0.0 |
| :--- | :--- | :--- |
| **Kaltstart bis bedienbare UI** | `< 1,2 Sekunden` | ~2,5 bis 4 Sekunden (Electron Start) |
| **RAM Verbrauch im Hauptfenster** | `< 110 MB` (typisch 60 bis 90 MB) | ~220 bis 380 MB |
| **CPU Last bei 1000 Hz Live Anzeige** | `< 1,5 %` auf i7 13700K | höher durch Chromium/Node IPC |
| **CPU Last bei 8000 Hz Benchmark** | `< 3,5 %` (0 Byte GC Allokation im Input Loop) | nicht nativ messbar |
| **Hintergrundlast beim Spielen** | **`0,0 %`** (App geschlossen, Settings im Onboard Speicher) | `0,0 %` (gleiche Stärke erhalten) |
| **Installationsgröße auf Datenträger** | **`< 45 MB`** | `298,1 MB` |
| **Messauflösung Polling Engine** | **< 1 Mikrosekunde** (`Stopwatch.GetTimestamp()` / QPC) | unbestimmt |

### Datenfluss für echte 8000 Hz ohne UI Ruckeln

1. Der **Native Input Thread** liest rohe HID/Raw Input Pakete mit `Highest` Thread Priorität ein und stempelt jedes Paket sofort mit `Stopwatch.GetTimestamp()`.
2. Jedes Intervall (`deltaUs`) wandert in einen **Lock Free RingBuffer** für die Benchmark Statistik (keine Paketverluste, auch bei 8000 Paketen pro Sekunde).
3. Die **WebView2 UI** erhält niemals 8000 einzelne JSON Events pro Sekunde (das würde jeden Renderer blockieren), sondern zieht bzw. empfängt einen **kompakten Telemetrie Frame synchron zur Monitorfrequenz** (z. B. 60, 120 oder 144 Hz) inklusive aggregierter Hochfrequenz Statistik (Ø Hz, Min/Max Intervall, 1% / 5% Ausreißer, aktuelle Rohachse).

---

## 5. Fehlerbehandlung, Protokollierung und Sicherheit

### 5.1 Fehlerbehandlung & Logging
* **Strukturiertes Logging (Serilog):** Rotierende Logdateien unter `%LOCALAPPDATA%\StickLabsRevolution\logs\` (maximal 5 Dateien à 5 MB, keine sensitiven Nutzerdaten).
* **Robuste Hardware Schicht:** USB Disconnect während eines Lese oder Schreibvorgangs darf die Anwendung niemals zum Absturz bringen. Jede HID Operation arbeitet mit klaren Timeouts, Fehlercodes und sauberer Ressourcenfreigabe (`SafeFileHandle`).
* **Globale Exception Grenze:** Unbehandelte Fehler in Backend oder UI erzeugen einen lesbaren Diagnosebericht mit Kopierfunktion, ohne lokale Profildaten zu beschädigen (atomares Schreiben über temporäre Datei + `File.Replace`).

### 5.2 Sicherheitskonzept
* **Kein Administratorzwang im Normalbetrieb:** Reguläre Diagnose, Profiling und USB HID Benutzerzugriffe laufen im normalen Benutzerkontext (`asInvoker`).
* **Strikte WebView2 Härtung:** Keine externen Skripte, kein Remote Code Loading, strikte Content Security Policy (`default-src 'self'`), deaktivierte Standard DevTools in Release Builds, whitelisted IPC Kommandos mit Schema Validierung.
* **Lokaler OBS Server isoliert:** Bindet ausschließlich an `127.0.0.1` (Loopback), niemals an `0.0.0.0`, standardmäßig **deaktiviert** bis der Nutzer ihn explizit einschaltet.
* **Schutz der Controller Hardware:** Vor jedem Schreiben in den Onboard Speicher wird zuerst der aktuelle Zustand gelesen, validiert und als automatisches Backup gesichert. Unbekannte oder unvollständig verifizierte Pakete werden strikt blockiert (**Fail Closed Prinzip**).

---

## 6. Updatefähigkeit und Windows Produktpaket

### 6.1 Regulärer Windows Installer (kein Bastelstart)
* **Installer Technologie:** **Inno Setup 6** (alternativ WiX/MSIX) erzeugt eine saubere, eigenständige `StickLabsRevolution-Setup-x64.exe`.
* **Installationsmerkmale:**
  * Reguläre Installation unter `%LOCALAPPDATA%\Programs\StickLabsRevolution` (oder optional `C:\Program Files\StickLabsRevolution`)
  * Automatischer Eintrag im **Windows Startmenü**
  * Optionale **Desktop Verknüpfung** (per Checkbox wählbar)
  * Registrierung unter **Windows Apps & Features** mit vollständigem, sauberem Deinstallationsprozess (inkl. optionaler Nachfrage, ob lokale Profile behalten werden sollen)
  * Automatische Prüfung auf Microsoft Edge WebView2 Runtime (unter Windows 10/11 bereits vorhanden, Bootstrapper Fallback integriert)
  * **Null Batch Dateien, null dauerhaft geöffnetes Terminal, sofortiger Direktstart als echte Windows GUI Anwendung**

### 6.2 Update Mechanismus
* Optionale, manuell oder beim Start prüfbare Update Benachrichtigung über signierte GitHub Release Manifeste (JSON mit SHA 256 Prüfsumme).
* Kein erzwungenes Hintergrund Update ohne Nutzerzustimmung.
* Rollback sichere Datenmigration durch strikte Schema Versionierung (`schemaVersion` in allen Profil und Einstellungsdateien).
