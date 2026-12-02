# 01 | Bestandsaufnahme und Analyse: Stick Labs 3.8.0.0

**Projekt:** STICK LABS REVOLUTION  
**Phase:** Analyse und Konzeption (vor Implementierungsfreigabe)  
**Referenzsystem:** Stick Labs, Version `3.8.0.0` (unverändert, nur lesend geprüft)  
**Datum:** 02.12.2026

---

## 1. Bestandsaufnahme von Stick Labs 3.8.0.0

### 1.1 Nachweisbare Erkenntnisse (lokal verifiziert und öffentlich dokumentiert)

Die lokale Installation von Stick Labs wurde ausschließlich lesend über Windows Paketmetadaten (`Get-AppxPackage`), die Verzeichnisstruktur, `AppxManifest.xml` sowie `package.json` geprüft. Keine Datei wurde verändert, entfernt oder dekompiliert.

| Merkmal | Nachweisbarer Befund |
| :--- | :--- |
| **Paketname (MSIX)** | `StickLabs.StickLabs` (`StickLabs.StickLabs_fcnp91evvgbha`) |
| **Installierte Version** | `3.8.0.0` (intern in `package.json`: `"name": "g7-stick-lab"`, `"version": "3.8.0"`) |
| **Installationspfad** | `C:\Program Files\WindowsApps\StickLabs.StickLabs_3.8.0.0_x64__fcnp91evvgbha` |
| **Herausgeber / Autor** | `Stick Labs` (`AppxManifest.xml`) / `"author": "Kai"`, `"license": "UNLICENSED"` |
| **Bereitstellungsform** | Windows MSIX Desktop Bridge Paket (`x64`, `runFullTrust`, Zielsystem ab Windows 10 `10.0.14316.0`) |
| **Gesamtgröße auf Datenträger** | `298.117.334` Bytes (ca. 284,3 MiB / 298,1 MB) |
| **Hauptdatei** | `app\Stick Labs.exe` (`188.869.632` Bytes, ca. 180,1 MiB) |
| **Erkennbares Framework** | **Electron** (`LICENSE.electron.txt`, `LICENSES.chromium.html`, `v8_context_snapshot.bin`, `d3dcompiler_47.dll`, `ffmpeg.dll`, `libGLESv2.dll`, `icudtl.dat`, `vk_swiftshader.dll`) |
| **Build Struktur** | `out\main\index.js`, `out\preload\index.js`, `out\renderer\index.html` mit gehashten Vite Bundles (`index-DCbMQ3g6.js` mit 1,25 MB, `index-CrNHnS1e.css` mit 357 KB) |
| **Sichtbare Node Abhängigkeiten** | `node-hid` (`^3.4.0`) für USB HID Gerätezugriff, `electron-updater` (`^6.8.9`) für Updates |
| **Nativer Hilfsprozess** | `bin\GipHelper.exe` (ohne Versionsmetadaten; deutet auf Anbindung für Microsoft Gaming Input Protocol / Xbox GIP hin) |
| **Hinterlegte Controller Assets** | `G7ProCE` (GameSir G7 Pro 8K), `T3CE` (GameSir Tarantula 8K), `Apex5` (Flydigi Apex 5), `HyperStrike`, `SaberPlus` (LeadJoy Saber Plus), `XenoPro` (LeadJoy Xeno Pro), `VoidGenesis` (Void GENESIS) |
| **Unterstützte Sprachen (Manifest)** | `en-US`, `zh-CN`, `ja-JP`, `ru-RU`, `es-ES`, `fr-FR` (**keine deutsche Lokalisierung `de-DE`**) |
| **Lokal angeschlossene Referenzhardware** | GameSir Controller mit `VID_3537` und `PID_10B7` (GameSir G7 Pro 8K PC / Championship Edition), sichtbar als XInput Gerät (`MI_00`) sowie herstellerdefiniertes HID Interface (`MI_01&COL04`) |

### 1.2 Vermutungen und nicht überprüfbare Interna (klar abgegrenzt)

Da der Quellcode unter `"license": "UNLICENSED"` steht und bewusst weder dekompiliert noch analysiert wird, bleiben folgende Punkte als **nicht verifizierte Annahmen** markiert:

* **Proprietäre HID/GIP Protokolldetails:** Exakte Bytefolgen, Report IDs, Checksummen und Speicheradressen für das Schreiben in den Onboard Speicher einzelner Controller (insbesondere Flydigi, LeadJoy, HyperStrike, Void GENESIS) sind nicht aus Stick Labs verifizierbar. Für GameSir `VID_3537` existieren jedoch unabhängige öffentliche Open Source Referenzen (z. B. 64 Byte Vendor HID Kommandos).
* **Interne Lizenzprüfung (Stick Labs Pro):** Wie die Aktivierung, Validierung und Speicherung der Pro Freischaltung intern umgesetzt ist, wird weder untersucht noch nachgebaut.
* **Algorithmik von Smart Curve Maker und Aim Trainer:** Die genauen mathematischen Berechnungen hinter Kurvenvorschlägen und Tracking Metriken sind nicht einsehbar.
* **Interne Speicherverwaltung und IPC Taktung:** Die exakte Abtastrate zwischen `node-hid` bzw. `GipHelper.exe`, dem Electron Main Prozess und dem Chromium Renderer lässt sich ohne Laufzeitprofiling nicht auf die Mikrosekunde beziffern; bauartbedingt existiert jedoch eine IPC Brücke zwischen nativem Zugriff und JavaScript Renderer.

---

## 2. Übersicht der tatsächlich feststellbaren Funktionen

Auf Basis der Paketbeschreibung (`AppxManifest.xml`), der offiziellen Microsoft Store Angaben sowie der öffentlichen Release Notes zu Version `3.8.x` (`Realkiyoshii/stick-labs`) bietet Stick Labs 3.8.0.0 folgenden Funktionsumfang:

### 2.1 Kernfunktionen (Basisversion)

1. **Direktes Schreiben in den Onboard Speicher:** Konfigurationen werden direkt auf dem Controller gespeichert. Während des Spielens sind weder Hintergrundtreiber noch Input Injection oder aktive Overlays erforderlich. Einstellungen bleiben plattformübergreifend und turnierkonform erhalten.
2. **Analogstick Antwortkurven:** Punktweise Bearbeitung eigener Reaktionskurven für linken und rechten Stick, Auswahl vordefinierter Presets sowie Unterstützung des *Smart Curve Maker*.
3. **Totzonen Konfiguration:** Getrennte Einstellung innerer und äußerer Totzonen (sowie Anti Deadzone je nach Modell) pro Stick zur Driftkompensation und Wegoptimierung.
4. **Polling Rate Steuerung:** Anpassung der USB Abfragerate auf bis zu `8000 Hz` bei unterstützter Hardware (z. B. GameSir G7 Pro 8K, Tarantula 8K).
5. **Tasten und Paddle Belegung:** Umbelegung von Aktionstasten, Triggern und rückseitigen Paddles.
6. **Live Eingabe Diagnose:** Echtzeit Visualisierung der Stickpositionen zur Prüfung von Zentrierung, Drift und Außenradius.
7. **Profil Sicherung und Wiederherstellung:** Export, Backup und Restore von Controller Profilen.
8. **Community Kurven Teilen:** Austausch von Antwortkurven über teilbare Codes.
9. **Controller und Stream Overlays (seit 3.8.x kostenfrei):** Anpassbare Controller Grafiken (Gehäuse, Griffe, Stickringe, Tasten, Trigger), reaktive Tasteneffekte (inkl. weichem Ausblenden), Presets und Ausgabe als OBS Browser Source.

### 2.2 Erweiterte Funktionen (Stick Labs Pro)

1. **Automatischer Spiel Profilwechsel:** Erkennung gestarteter Spiele und automatisches Umschalten des passenden Profils oder Hardware Slots.
2. **Unbegrenzte lokale Profile:** Verwaltung beliebig vieler lokaler Profile mit Übertragung auf die begrenzten Controller Slots.
3. **Integrierter Aim Trainer 1.0:** Tracking Übungen ohne Schussmechanik mit Sitzungsstatistiken (Tracking Fehler, längste Haltezeit, Ausreißer pro Minute) und Anbindung an den Kurveneditor.
4. **Spielzeit Erfassung:** Protokollierung der Spielzeit pro Titel inklusive aktivem Profil.
5. **Animierte GIF Controller Skins:** Anpassbare GIF Texturen für App Vorschau und OBS Overlay mit Steuerung für Geschwindigkeit, Zoom, Deckkraft und Zielbereich.

---

## 3. Analyse der Benutzeroberfläche und Bedienung

### 3.1 Aufbau und Navigation

* **Struktur:** Klassische Web App Desktop Oberfläche innerhalb eines Electron Fensters mit modularer Tab bzw. Bereichsnavigation rund um die Kernaufgaben: Live Diagnose/Dashboard, Antwortkurven, Totzonen, Leistung/Polling Rate, Tastenbelegung/Profile, Stream Overlay sowie Pro Module (Aim Trainer, Auto Switch, Statistik).
* **Arbeitsablauf:** Kabelgebundenes Anschließen des Controllers → Geräteerkennung über HID/GIP → Laden des aktuellen Hardware Profils → Visuelles Anpassen von Kurven, Totzonen oder Belegung mit direkter grafischer Rückmeldung → Speichern auf den Onboard Speicher → App schließen und ohne Hintergrundlast spielen.

### 3.2 Ergonomie und visuelle Bewertung

* **Positiv:** Der Arbeitsablauf ist zielgerichtet auf kompetitive Spieler zugeschnitten. Das visuelle Feedback beim Ziehen von Kurvenpunkten und die unmittelbare Vorschau der Stickposition senken die Einstiegshürde deutlich gegenüber nüchternen Herstellertools.
* **Schwächen in der Oberfläche und Bedienung:**
  * **Fehlende deutsche Sprache:** Nutzer im deutschsprachigen Raum erhalten ausschließlich Englisch oder fünf weitere Sprachen ohne `de-DE`.
  * **Monolithische Web App Haptik:** Mit einem einzelnen 1,25 MB Renderer Bundle und Standard Chromium Fenster wirkt die Anwendung technisch wie eine verpackte Webseite und nicht wie ein natives Windows Präzisionswerkzeug.
  * **Begrenzte Diagnosetiefe:** Die Live Anzeige prüft Zentrierung und Drift visuell, bietet aber keine tiefgehende messtechnische Auswertung mit harten Kennzahlen (gemessene reale Polling Rate in Hz, Jitter in Millisekunden, 1% / 5% Perzentile der Intervallzeiten, Circularity Error in Prozent, Achsen Symmetrie, Trigger Linearität).
  * **Paywall Trennung im Workflow:** Nützliche Komfortfunktionen wie unbegrenzte lokale Profile, Spielprofil Automatik und Aim Training sind hinter einer kostenpflichtigen Pro Schranke getrennt.
  * **Harte Hardware Eingrenzung:** Nutzer mit anderen hochwertigen Controllern (z. B. Razer Wolverine V3 Pro, DualSense Edge, Xbox Elite Series 2, Standard XInput/HID Pads) gehen leer aus, da Diagnose, Benchmarking, Aim Training und OBS Overlay stark an die Liste der 7 unterstützten Onboard Modelle gekoppelt sind.

---

## 4. Bewertung der Stärken und Schwächen

### 4.1 Stärken von Stick Labs 3.8.0.0 (unbedingt übernehmen und weiterdenken)

1. **Zero Background Philosophie:** Konfiguration landet im Hardware Speicher; während des Spiels läuft kein aufdringlicher Treiber und keine Input Injection. Das ist goldrichtig für Anticheat Kompatibilität, minimale Latenz und Turniertauglichkeit.
2. **Kein Kontozwang, keine Werbung:** Direkter Start ohne Login Hürde, Cloud Zwang oder Werbebanner.
3. **Praxisnahe Funktionsauswahl:** Kurveneditor, getrennte Innen/Außentotzonen, Polling Rate, Profil Backup und OBS Browser Source decken echte Bedürfnisse ambitionierter Spieler ab.
4. **Teilbare Konfigurationen:** Kurze Share Codes für Kurven ermöglichen schnellen Austausch in der Community.

### 4.2 Schwächen und Optimierungspotenziale (Ansatzpunkte für STICK LABS REVOLUTION)

| Bereich | Beobachtete Schwäche bei Stick Labs 3.8.0.0 | Konkrete Verbesserung in STICK LABS REVOLUTION |
| :--- | :--- | :--- |
| **Ressourcen und Fußabdruck** | ~298 MB Installationsgröße durch gebündeltes Chromium + Node.js (`Stick Labs.exe` allein 180 MB) | Natives .NET 10 Backend + System WebView2 (~15 bis 35 MB Paketgröße, drastisch geringerer RAM Bedarf) |
| **Hardware und Messpräzision** | `node-hid` + externes `GipHelper.exe` + JS Event Loop ohne hochauflösendes Hardware Benchmarking | Dedizierter nativer C# High Priority Thread mit Win32 Raw Input, `hid.dll`, `Windows.Gaming.Input` und `QueryPerformanceCounter` (Sub Mikrosekunden Genauigkeit bis 8000 Hz) |
| **Messbarkeit statt Bauchgefühl** | Keine harte Statistik für Polling Stabilität, Jitter, Circularity Error oder Latenzverlauf | Vollständiges Messlabor: echte Polling Rate (Ø / Min / Max), Intervall Jitter (1% / 5% Ausreißer), Circularity Error (%), Drift Vektor, Achsen Totzonen Audit, Export als Bericht |
| **Hardware Kompatibilität** | Beschränkt auf wenige unterstützte Onboard Modelle | Zweistufige Architektur: **Universal Engine** für jeden Windows Controller (Diagnose, Benchmark, Aim Lab, OBS Overlay, Profil Tresor) + **Modulare Hardware Adapter** für direktes Onboard Schreiben (Start mit GameSir G7 Pro `VID_3537`) |
| **Sprache und Zielgruppe** | Kein Deutsch (`de-DE` fehlt im Manifest) | Vollständig zweisprachig ab Version 1.0 (Deutsch als Primärsprache + Englisch umschaltbar) |
| **Visuelle Qualität** | Solide Gamer Web UI, aber ohne durchgängiges Studio Designsystem oder Light Mode | Eigenständiges Studio Designsystem (Carbon Graphite Dark Mode + Studio Alabaster Light Mode), 4px/8px Grid, konsistente Vektor Icons, präzise Telemetrie Typografie |
| **Verteilung und Installer** | MSIX Store Bindung oder manuelles GitHub Archiv | Regulärer Windows Installer (EXE Setup) mit Startmenü Eintrag, optionaler Desktop Verknüpfung, sauberer Deinstallation, digitaler Prüfsumme und optionalem Silent Update |
