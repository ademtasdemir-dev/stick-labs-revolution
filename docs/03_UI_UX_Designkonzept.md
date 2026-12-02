# 03 | Professionelles UI/UX Designkonzept: STICK LABS REVOLUTION

**Zielsetzung:** Internationales Software Designstudio Niveau (orientiert an industrieller Präzisionsmesstechnik und modernen Pro Tools wie Linear, Raycast, Ableton und Teenage Engineering). Keine typische Neon Gamer Überladung, keine generische KI Dashboard Optik, keine unruhigen Kartenwüsten.

> Eine interaktive visuelle Referenz dieses Designsystems liegt direkt im Projektordner unter [`04_UI_UX_Design_Showcase.html`](file:///C:/Users/AdemTasdemir/Documents/Projekte/StickLabsRevolution/docs/04_UI_UX_Design_Showcase.html).

---

## 1. Visuelle Identität und Markenführung

* **Charakter:** Technisch präzise, ruhig, kompromisslos klar, hochwertig verarbeitet.
* **Oberflächenphilosophie:** Tiefe entsteht nicht durch schrille Farbverläufe oder übertriebene Schlagschatten, sondern durch fein abgestufte neutrale Ebenen, 1px Haarlinien (Hairline Borders) und punktgenau eingesetzte Signalfarben.
* **Farbdisziplin:** 90 % neutrale Architekturflächen, 8 % typografische Hierarchie, maximal 2 % funktionale Akzentfarben für aktive Zustände, Messkurven und Warnungen.

---

## 2. Farbsystem (Dark Mode Primär + Light Mode Optional)

Alle Text und Bedienelemente erfüllen mindestens **WCAG 2.1 AA** (Fließtext und Kennzahlen erreichen **AAA ≥ 7:1**).

### 2.1 Professioneller Dark Mode (*Obsidian Instrument*)

| Token | Hex Wert | Verwendung | Kontrast zu `#0C0E12` |
| :--- | :--- | :--- | :--- |
| `--bg-canvas` | `#0C0E12` | Hauptfenster Hintergrund (tiefes Graphit, kein hartes `#000000`) | Basis |
| `--bg-surface-1` | `#12151B` | Sidebar, primäre Panels und Arbeitsflächen | Subtile Stufe |
| `--bg-surface-2` | `#181C24` | Interaktive Karten, Eingabefelder, Toolbar Gruppen | Deutliche Stufe |
| `--bg-surface-3` | `#202632` | Hover Zustände, aktive Listenpunkte | Klar abgesetzt |
| `--border-subtle` | `rgba(255, 255, 255, 0.07)` | Strukturierende 1px Haarlinien | Unaufdringlich |
| `--border-strong` | `rgba(255, 255, 255, 0.14)` | Fokussierte Controls, aktive Container | Präzise |
| `--text-primary` | `#F3F5F8` | Überschriften, aktive Messwerte, Hauptlabels | **17,4 : 1 (AAA)** |
| `--text-secondary` | `#9CA6B8` | Beschreibungen, Achsenbeschriftungen, Metadaten | **7,7 : 1 (AAA)** |
| `--text-muted` | `#667085` | Inaktive Hinweise, Rasterbeschriftungen | **4,1 : 1** |
| `--accent-primary` | `#38BDF8` | Precision Cyan: primäre Aktionen, linker Stick, aktive Auswahl | **9,8 : 1 (AAA)** |
| `--accent-secondary` | `#F43F5E` | Signal Crimson: rechter Stick, kritische Abweichungen, Drift Warnung | **5,2 : 1 (AA)** |
| `--status-ok` | `#10B981` | Hardware verbunden, Onboard Sync erfolgreich, optimaler Wert | **8,1 : 1 (AAA)** |
| `--status-warn` | `#F59E0B` | Erhöhter Jitter, ungespeicherte Änderungen, Totzonen Hinweis | **10,4 : 1 (AAA)** |

### 2.2 Hochwertiger Light Mode (*Studio Alabaster*)

| Token | Hex Wert | Verwendung |
| :--- | :--- | :--- |
| `--bg-canvas` | `#F5F6F8` | Ruhiger heller Arbeitsgrund ohne grelles Reinweiß |
| `--bg-surface-1` | `#FFFFFF` | Panels, Arbeitsflächen, Diagramm Container |
| `--bg-surface-2` | `#EEF1F5` | Eingabefelder, sekundäre Steuerleisten |
| `--border-subtle` | `rgba(15, 23, 42, 0.09)` | Feine architektonische Trennlinien |
| `--text-primary` | `#0F172A` | Primärtext und Kennzahlen (Kontrast > 16:1) |
| `--text-secondary` | `#475569` | Sekundärtext und Labels (Kontrast > 7:1) |
| `--accent-primary` | `#0284C7` | Abgedunkeltes Precision Cyan für optimalen Kontrast auf Hell |
| `--accent-secondary` | `#E11D48` | Abgedunkeltes Signal Crimson |

---

## 3. Typografie und Datenlesbarkeit

* **UI Schriftart:** `Inter` (Fallback: `Segoe UI Variable`, `Segoe UI`, `sans-serif`) für perfekte Windows ClearType Darstellung.
* **Telemetrie & Messwerte:** `JetBrains Mono` (Fallback: `Cascadia Mono`, `Consolas`, `monospace`) mit aktivierten `font-variant-numeric: tabular-nums`. Dadurch springen 8000 Hz Live Zahlen niemals horizontal hin und her!

| Stufe | Größe / Zeilenhöhe | Gewicht | Verwendung |
| :--- | :--- | :--- | :--- |
| **Display Metric** | `28px / 32px` | 600 (Mono Tabular) | Hauptkennzahlen (z. B. `7994 Hz`, `0.12 ms`) |
| **View Title** | `20px / 28px` | 600 (Tracking `-0.02em`) | Titel der aktiven Hauptansicht |
| **Section Header** | `13px / 18px` | 600 (Uppercase `+0.06em`) | Modul und Panel Überschriften |
| **Body / Control** | `13px / 20px` | 400 / 500 | Labels, Beschreibungen, Button Beschriftungen |
| **Micro / Telemetry** | `11px / 16px` | 500 (Mono) | Koordinaten, Achsenraster, Hardware IDs (`VID_3537`) |

---

## 4. Raster, Abstände und Fensterarchitektur

* **Basiseinheit:** Striktes **4px / 8px Spacing System** (`4, 8, 12, 16, 20, 24, 32px`).
* **Radien:** Technisch reduziert und einheitlich: `12px` für Hauptpanels, `8px` für Buttons/Inputs, `6px` für Badges/Segmente.
* **Fensterlayout (ab `1280 × 760` optimal, skaliert sauber auf `2560 × 1440` WQHD):**
  1. **Schlanke native Titelleiste (`40px`):** App Kennung links, kompakter **Controller Status Pill** mittig (zeigt Modell, Modus z. B. `USB 8K` und Sync Status), globale Aktionen rechts (Theme Switch, Sprache `DE/EN`, Fensterkontrollen).
  2. **Linke Navigationsleiste (`220px`, auf `64px` einklappbar):** Klare Gruppierung in drei logische Zonen ohne überladene Untermenüs:
     * *ANALYSE:* Übersicht & Live Labor, Polling & Jitter Benchmark
     * *TUNING:* Kurven Studio, Totzonen & Trigger, Tasten & Paddles
     * *SYSTEM:* Profil Tresor, OBS Overlay Studio, Aim & Tracking Labor, Einstellungen
  3. **Hauptarbeitsfläche (Fluid Canvas):** Maximal 2 Spalten Struktur (links primäre visuelle Bühne wie Kurven Canvas oder Dual Stick Oszilloskop, rechts präziser Inspector mit Parametern und numerischen Eingaben).
  4. **Kontextuelle Aktionsleiste (nur bei ungespeicherten Änderungen):** Dezent am unteren Rand eingeblendet mit exaktem Diff Hinweis (*"3 Parameter geändert"*), Button **Verwerfen**, Button **Lokal sichern** und Primäraktion **Auf Controller schreiben**.

---

## 5. Icon System und Mikro Interaktionen

* **Icon System:** Einheitliche `1.5px` Stroke Vektor Icons im `20 × 20px` Raster (Lucide / maßgeschneiderte technische SVG Glyphen für Stick, Trigger, Kurve, Oszilloskop und Chip Speicher). Niemals gemischte Icon Stile oder bunte Emojis in der Produktionsoberfläche.
* **Animationen (streng funktional, `prefers-reduced-motion` respektiert):**
  * Seitenwechsel: `140ms` subtiler Opacity und `4px` Y Übergang (`cubic-bezier(0.2, 0.8, 0.2, 1)`).
  * Canvas Telemetrie: nativ an Monitor Bildwiederholrate gekoppelt (`requestAnimationFrame`, 120/144/240 Hz), komplett ohne CSS Transitions auf Live Messwerten.
  * Hardware Sync Bestätigung: präziser Fortschrittsbalken + 300ms Bestätigungs Impuls im Status Pill (inkl. Prüfsumme).

---

## 6. Spezifikation der 7 Kernansichten

### Ansicht 1: Übersicht & Live Telemetrie (Startansicht)
* **Oben:** Kompakte Gerätekarte mit Hardware Vektoransicht, VID/PID, Verbindungsmodus, aktivem Hardware Slot und Fähigkeits Badges (*Universal*, *Onboard Sync*).
* **Mitte:** Dual Stick Präzisions Oszilloskop (linker Stick in Precision Cyan, rechter Stick in Signal Crimson) mit Echtzeit Vektor, 16 Bit Rohwert Anzeige (`X / Y`), Drift Radius in Prozent und einblendbarem Circularity Trail.
* **Unten:** Live Trigger Balken (`LT / RT` mit Auslösepunkt Linie) und minimalistische Tastenmatrix mit sofortigem Leuchtfeedback.

### Ansicht 2: Kurven Studio
* **Links (65 % Breite):** Hochauflösender interaktiver Koordinaten Graph (`0 %` bis `100 %` Eingabe vs. Ausgabe) mit magnetischem Raster, Bézier/Kontrollpunkten, direkter Anzeige der **echten Stickposition als laufender Fadenkreuzpunkt auf der Kurve** sowie optionaler Ghost Kurve zum direkten A/B Vergleich.
* **Rechts (35 % Breite):** Getrennte Umschaltung `Linker Stick | Rechter Stick | Gekoppelt`, kuratierte Presets (*Linear*, *Dynamic*, *Precision Micro*, *Aggressive*), numerische Punkttabelle für 100 % reproduzierbare Eingabe, Share Code Import/Export (`SLR1:...`) und One Click Simulation.

### Ansicht 3: Totzonen, Circularity & Trigger
* **Visuell:** Konzentrische Präzisionsringe pro Stick (innere Totzone, äußere Grenze, aktueller Ruhe Drift Vektor als Messpunkt) + **Auto Kalibrierungs Empfehlung** (*"Gemessener Ruhedrift: 1.8 % → Empfohlene Innentotzone: 2.5 %"*).
* **Circularity Audit:** 360 Grad Rundlauftest mit farblicher Hervorhebung von Über oder Untersteuerung und exaktem **Circularity Error in Prozent** (wie professionelle Gamepad Tester, jedoch nativ mit voller USB Abtastrate).
* **Trigger:** Hair Trigger Schwellenwerte und lineare Wegkurve für `LT` und `RT`.

### Ansicht 4: Polling Rate & Jitter Benchmark
* **Oben:** 4 klare Messkacheln in Tabular Mono: **Ø Polling Rate (Hz)**, **Ø Intervall (ms)**, **1 % Ausreißer (ms)**, **Stabilitätsindex (%)**.
* **Mitte:** Echter Echtzeit Zeitreihen Graph der Paketabstände (analog zu Frametime Graphen in CapFrameX) plus Histogramm der Intervallverteilung.
* **Steuerung:** Messdauer (`5 s`, `15 s`, `30 s`, `Kontinuierlich`), Start/Stopp, Snapshot Vergleich (z. B. `1000 Hz` vs. `4000 Hz` vs. `8000 Hz`) und Export als CSV/JSON/HTML Messbericht.

### Ansicht 5: Tasten, Paddles & Profile (Profil Tresor)
* **Mapping:** Klare visuelle Zuweisung von Face Buttons und Back Paddles mit Konfliktprüfung.
* **Profil Tresor:** Unbegrenzte lokale Profile mit Tags (z. B. *Warzone Ranked*, *Apex*, *Standard*), Suchfeld, Zeitstempel, automatischen **Pre Write Backups** und Side by Side Parameter Vergleich (Diff Ansicht).

### Ansicht 6: OBS Overlay Studio
* **Links:** Live Vorschau des transparenten Stream Overlays (auf Schachbrett oder dunklem Spiel Hintergrund) mit Auswahl sauberer Vektor Skins, Farbanpassung pro Element, Stick Trail Nachleuchtdauer und optionalem Mini Polling Counter.
* **Rechts:** Lokaler Overlay Server Schalter (`http://127.0.0.1:47890/overlay`), One Click Kopieren der OBS Browser Source URL, Auflösungs Presets und Preset Verwaltung.

### Ansicht 7: Aim & Tracking Labor (Phase 3 / P2)
* **Fokus:** Ablenkungsfreier Vollbild Trainings Canvas (Smooth Tracking, Reactive Strafe, Micro Flick) mit messbaren Ergebnissen: *Time on Target (%)*, *Ø Abweichung (°)*, *Überschwinger*, *Reaktionszeit (ms)* – direkt koppelbar an zwei gespeicherte Antwortkurven für objektiven A/B Nachweis.

---

## 7. Kernkomponenten des Designsystems

1. **Precision Slider + Numeric Scrubber:** Kombinierter Schieberegler mit direktem Zahlenfeld, Pfeiltasten Feinschritt (`0.1 %` / `1 %`) und Doppelklick zum Zurücksetzen auf Standardwert.
2. **Segmented Control:** Harte, verzögerungsfreie Umschaltung für Modi (`Linker Stick / Rechter Stick`, `Dark / Light`, `1000 / 2000 / 4000 / 8000 Hz`).
3. **Status Pill & Capability Badges:** Kompakte, farbcodierte Systemindikatoren ohne Textüberladung.
4. **Telemetry Canvas Widget:** GPU beschleunigter High DPI Canvas Wrapper (`devicePixelRatio` skaliert) mit konsistentem Achsenraster und Fadenkreuz.
5. **Non Blocking Toast & Sync Bar:** Fehlerfreie Rückmeldung für Backup, Export und Hardware Schreibvorgänge inklusive kopierbarer Detaildiagnose bei Gerätefehlern.
