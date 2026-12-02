# 06 | Entwicklungsplan & Roadmap: STICK LABS REVOLUTION

**Projekt:** STICK LABS REVOLUTION  
**Arbeitsweise:** Phasenweise Umsetzung mit klaren Abnahmekriterien, automatisierten Tests und dokumentierten Sicherungsständen vor jedem Meilenstein.  
**Wichtig:** Die Implementierung startet erst nach ausdrücklicher Freigabe dieses Gesamtkonzepts.

---

## 1. Übersicht der Entwicklungsphasen

| Phase | Ziel & Liefergegenstand | Priorität | Messbares Abnahmekriterium |
| :--- | :--- | :--- | :--- |
| **Phase 0** | **Fundament & Projektgerüst** | P0 | Git Repository, .NET 10 Solution, React/TS UI Projekt, WebView2 Host startet nativ ohne Konsole, Logging & CI Testrunner aktiv |
| **Phase 1** | **Designsystem & Navigations Shell** | P0 | Vollständiger Obsidian Dark Mode & Alabaster Light Mode, `DE/EN` Sprachumschaltung, 40px Titelleiste, Sidebar, alle Basis Komponenten pixelgenau nach Designspezifikation |
| **Phase 2** | **Universal Input Engine & Messlabor** | P0 | Echte Erkennung angeschlossener Controller (inkl. GameSir `VID_3537&PID_10B7`), 16 Bit Dual Stick Oszilloskop, Circularity Error (%), Drift Audit, QPC Polling & Jitter Benchmark bis 8000 Hz + Export |
| **Phase 3** | **Kurven Studio, Totzonen & Profil Tresor** | P0 | Interaktiver Kurveneditor mit Live Fadenkreuz, A/B Ghost Kurve, Share Codes (`SLR1:`), Totzonen & Trigger Kalibrierung, Profil Tresor mit Diff & JSON Schema Validierung |
| **Phase 4** | **Hardware Adapter Engine (Onboard Sync)** | P1 | Modulares `IControllerHardwareAdapter` SDK, verifizierter Read/Write Adapter für GameSir `VID_3537` (inkl. automatischem Pre Write Backup & Verify after Write), transparente Capability Badges |
| **Phase 5** | **OBS Overlay Studio & Aim Tracking Labor** | P1 / P2 | Eingebetteter Loopback Server `127.0.0.1` mit OBS Browser Source Vorschau, Vektor Controller Skins, optionales Aim & Tracking Labor mit objektivem Kurven A/B Vergleich, optionaler Spiel Profil Wächter |
| **Phase 6** | **QS Vollprüfung, Installer & Release 1.0** | P0 | Vollständige End to End Funktionstests aller Module, Performance & RAM Audit, regulärer Windows Installer (`StickLabsRevolution-Setup-x64.exe`), Startmenü, saubere Deinstallation |

---

## 2. Detaillierter Phasenplan

### Phase 0: Fundament & Sicherungsstruktur (P0)
* Initialisierung des Git Repositories in `C:\Users\AdemTasdemir\Documents\Projekte\StickLabsRevolution` mit `.gitignore` und ersten Backup Tag `v0.0-konzept`.
* Anlegen der modularen .NET 10 Projekte (`Host`, `Core`, `Hardware`, `Adapters`, `OverlayServer`, `Tests`) sowie des Vite + React + TypeScript UI Projekts (`StickLabs.UI`).
* Einrichtung des WebView2 Hosts mit sauberer, typisierter IPC Brücke, dunkler nativer Windows Titelleiste und Serilog Protokollierung.

### Phase 1: Studio Designsystem & UI Architektur (P0)
* Implementierung sämtlicher CSS Design Tokens für **Obsidian Instrument (Dark)** und **Studio Alabaster (Light)**.
* Umsetzung der Kernkomponenten: `PrecisionSlider`, `NumericScrubber`, `SegmentedControl`, `StatusPill`, `CapabilityBadge`, `TelemetryCanvas`, `DiffSyncBar`.
* Einbindung von `Inter` und `JetBrains Mono` (lokal gebündelt für 100 % Offline Betrieb ohne Google Fonts Abhängigkeit!).
* Vollständige zweisprachige Ressourcen (`de-DE` Standard, `en-US` umschaltbar).

### Phase 2: Native Hardware Engine & 8000 Hz Messlabor (P0)
* Implementierung des allokationsfreien Raw Input / HID / XInput Readers auf dediziertem High Priority Thread mit `Stopwatch.GetTimestamp()` (QPC).
* **Live Labor:** Dual Stick 16 Bit Anzeige, Drift Vektor Messung, 360 Grad Circularity Audit mit prozentualer Fehlerberechnung, Trigger Linearität, Tastenmatrix.
* **Polling & Jitter Benchmark:** Exakte Erfassung von Ø Hz, Min/Max Hz, Ø Intervall, 1% und 5% Ausreißern sowie Echtzeit Zeitreihen Graph und Histogramm.
* Export von Messberichten als CSV, JSON und eigenständigem HTML Report.
* **Praxistest:** Verifikation direkt an der angeschlossenen GameSir G7 Pro Hardware (`VID_3537&PID_10B7`) sowie an Standard XInput Controllern.

### Phase 3: Kurven Studio, Totzonen & Profil Tresor (P0)
* Hochpräziser Canvas2D Kurveneditor (kubische Splines / Stützpunkte, magnetisches Raster, Tastatur Feinsteuerung, Echtzeit Eingabe Fadenkreuz, Ghost Kurve zum A/B Vergleich).
* Mathematischer Codec für kompakte, fehlergeprüfte Share Codes (`SLR1:...` mit CRC32).
* Totzonen & Trigger Ansicht mit automatischem Drift Analyse Assistenten.
* Profil Tresor in `%APPDATA%\StickLabsRevolution\profiles\` mit atomarem Speichern, Schema Validierung, Such/Tag Funktion und Parameter Diff Ansicht.

### Phase 4: Modulare Hardware Adapter Engine (P1)
* Definition der sauberen Schnittstelle `IControllerHardwareAdapter` (Read Config, Write Config, Get Capabilities, Validate Checksum, Backup Raw State).
* Entwicklung und strenge Verifikation des ersten Adapters für **GameSir `VID_3537`** auf Basis öffentlich dokumentierter HID Spezifikationen, beginnend mit **reinem Lese Modus (Read Only Audit)** vor dem ersten kontrollierten Schreibtest.
* Pflichtmechanismus: Automatisches Rohdaten Backup vor jedem Schreibvorgang + Rücklese Verifikation (**Verify after Write**).
* Architektur offen für zukünftige Adapter (z. B. weitere GameSir Varianten, DualSense, Flydigi) ohne Änderungen am Kernprogramm.

### Phase 5: OBS Overlay Studio, Aim Labor & Spielwächter (P1 / P2)
* Lokaler HTTP/WebSocket Server (`127.0.0.1`) für transparente OBS Browser Source Overlays mit identischen Vektor Skins, Stick Trails und Mini Polling Anzeige.
* Präzisions Aim & Tracking Labor (Smooth Tracking, Strafe, Micro Flick) mit reproduzierbaren Metriken (*Time on Target*, *Ø Fehler*, *Überschwinger*) zur objektiven Kurvenvalidierung.
* Optionaler, standardmäßig deaktivierter Spiel Profil Wächter (Prozesserkennung → Profil Hinweis oder Slot Wechsel).

### Phase 6: Qualitätssicherung & Windows Installer Release 1.0 (P0)
* Vollständiger QS Durchlauf gemäß Testmatrix (alle Kernfunktionen, nicht nur Teilmodule).
* Performance Audit gegen das Ressourcenbudget (RAM < 110 MB, Start < 1,2 s, 0 % Last nach Schließen, 8000 Hz Paketstabilität).
* Bau des regulären Windows Installers (`StickLabsRevolution-Setup-x64.exe`) mittels Inno Setup 6:
  * Startmenü Eintrag, optionale Desktop Verknüpfung, sauberer Deinstallationsprozess, keine Batch Dateien, kein Terminal Fenster.
* Abschlussprüfung auf sauberem Zielpfad (Installation → Erststart → Gerätetest → Deinstallation → Rückstandsprüfung).

---

## 3. Qualitätssicherung & Testmatrix

| Testbereich | Testart | Prüfkriterium |
| :--- | :--- | :--- |
| **Kurvenmathematik & Share Codes** | Automatisierte Unit Tests (`xUnit`) | Monotonie, Randwerte (`0.0` / `1.0`), Roundtrip Encode/Decode mit CRC32 Fehlererkennung |
| **Polling Engine & RingBuffer** | Belastungstest (`xUnit` + synthetische 8000 Hz Daten) | 0 Paketverluste, 0 Byte GC Allokation im Hot Path, exakte 1% / 5% Perzentilberechnung |
| **USB Hotplug & Fehlerfälle** | Manueller Hardware Test | Abziehen und Anstecken während Live Messung oder Benchmark führt zu sauberer Statusmeldung ohne Crash |
| **Onboard Write Sicherheit** | Kontrollierter Stufentest | Erst Read Only Verifikation, dann Backup Erstellung, dann Write + Verify + Rollback Test |
| **UI & Ergonomie** | Visueller & funktionaler Check (`1080p` & `1440p` WQHD) | Dark & Light Mode Kontraste, `DE/EN` Vollständigkeit, Tastaturnavigation, keine Überlappungen |
| **Windows Produktpaket** | Installations & Deinstallationstest | Saubere Installation, Startmenü Start ohne Konsole, rückstandsfreie Deinstallation |

---

## 4. Risikobewertung & Gegenmaßnahmen

1. **Risiko: Undokumentierte Modellabweichungen bei Onboard HID Protokollen**  
   *Gegenmaßnahme:* Striktes **Read Only First** Verfahren bei jedem neuen Hardware Adapter, verpflichtender Pre Write Snapshot und klare Anzeige der tatsächlich verifizierten Funktionen pro Gerät. Alle Universal Features funktionieren jederzeit unabhängig davon.
2. **Risiko: Fehlmessung bei hohen Polling Raten (4000 bis 8000 Hz) durch OS Timer Auflösung**  
   *Gegenmaßnahme:* Ausschließliche Nutzung von `QueryPerformanceCounter` (QPC) statt `DateTime` oder JS `performance.now()`, plus Verifikation über Raw Input Zeitstempel auf einem dedizierten Thread.
3. **Risiko: Visueller Qualitätsverlust durch schnelle UI Erweiterungen**  
   *Gegenmaßnahme:* Zentrales Token System und verpflichtende Komponentenbibliothek aus Phase 1; keine hartkodierten Farben oder Ad hoc Styles in einzelnen Ansichten.
4. **Risiko: Fehlender Inno Setup Compiler lokal (`ISCC.exe` aktuell nicht installiert)**  
   *Gegenmaßnahme:* In Phase 6 einmalige, saubere Bereitstellung von Inno Setup 6 (nach Freigabe) oder Nutzung eines portablen Build Skripts zur Erzeugung des regulären Windows EXE Installers.
