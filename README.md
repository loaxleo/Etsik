<p align="center"><img src="docs/logo.png" width="96" alt="loaleo PC Tool"></p>

<h1 align="center">loaleo PC Tool</h1>

<p align="center">
Ein kleiner, ruhiger Helfer für Windows-Laptops und -PCs.<br>
A small, quiet helper for Windows laptops and PCs.<br><br>
<a href="https://github.com/loaxleo/loaleo_pc_tool/releases/latest/download/loaleo_pc_tool.zip"><b>Download</b></a> · <a href="#deutsch">Deutsch</a> · <a href="#english">English</a>
</p>

---

## Deutsch

### Was es kann

| | |
|---|---|
| **Fokusmodus** | Ein grosser Knopf: Ton aus und an, mit einem Klick oder mit **Strg+Alt+M** von überall. |
| **PC-Check** | Zeigt nur, was zu tun ist (C: aufräumen, App-Updates, Virenschutz, Autostart, Windows Update), und **«Alles erledigen»** macht es der Reihe nach. |
| **C: aufräumen** | Temp-Dateien, Caches, Papierkorb, Windows-Datenträgerbereinigung, WinSxS. Automatisch, der Fortschritt läuft am Knopf mit. Persönliche Dateien und Downloads bleiben unberührt. |
| **App-Updates** | Alle Programme über winget aktualisieren. Optional still, ohne Admin-Abfrage pro App. |
| **WLAN-Regeln** | Pro WLAN: Ton stumm, Lautstärke 25 %, Energiesparmodus, Bluetooth aus oder an. Wird beim Trennen rückgängig gemacht. |
| **Akku** | Zustand, Ladezyklen und Kapazität im Verlauf (Klick auf die Prozentzahl oben). |
| **Autostart** | Programme, die mit Windows starten, ein- und ausschalten. |
| **Farben** | Weiss, Graphit und fünf sanfte Farbtöne; Deutsch und Englisch. |

Alles läuft lokal. Es werden keine Daten verschickt. Einzig die Update-Prüfung fragt GitHub nach der neuesten Version (abschaltbar).

### Installieren

1. **[loaleo_pc_tool.zip herunterladen](https://github.com/loaxleo/loaleo_pc_tool/releases/latest/download/loaleo_pc_tool.zip)**
2. Rechtsklick auf die ZIP → **Alle extrahieren**.
3. **`Install.cmd`** doppelklicken. Zeigt Windows *«Der Computer wurde durch Windows geschützt»*: **Weitere Informationen → Trotzdem ausführen**.

Es kommen keine Fragen. Nach ein paar Sekunden öffnet sich die App, die ZIP-Datei und der entpackte Ordner werden gelöscht.
Was Adminrechte braucht (Aufräum-Erinnerung, stille App-Updates), schaltest du in der App unter **Mehr → Automatik** ein.

Die App wird beim Installieren **auf deinem PC aus dem Quellcode gebaut** (`src/App.cs`, mit dem C#-Compiler, der in Windows enthalten ist). Es gibt keine fertige .exe.

### Updates

Ist eine neue Version da, steht oben rechts «… installieren». Ein Klick genügt; Einstellungen und Akku-Verlauf bleiben erhalten. Ein Klick auf die Versionsnummer sucht von Hand.

### Tasten

| Taste | |
|---|---|
| **1** | Fokusmodus an/aus |
| **2** | PC-Check |
| **3** | C: aufräumen |
| **4** | Mehr (Einstellungen) |
| **B** / **A** | Akku / Autostart |
| **T** / **F** | Weiss ↔ Graphit / nächste Farbe |
| **Esc** | Zurück / Schliessen |

### Deinstallieren

**Windows-Einstellungen → Apps → loaleo PC Tool → Deinstallieren.** Auf Wunsch bleiben Akku-Verlauf und Einstellungen für eine spätere Installation erhalten.

---

## English

### Features

| | |
|---|---|
| **Focus mode** | One big button: sound off and on, with a click or **Ctrl+Alt+M** from anywhere. |
| **PC check** | Shows only what needs doing (clean up C:, app updates, antivirus, startup apps, Windows Update), and **"Do it all"** does it one after another. |
| **Clean up C:** | Temp files, caches, recycle bin, Windows Disk Cleanup, WinSxS. Automatic, progress shows on the knob. Personal files and Downloads are never touched. |
| **App updates** | Update all programs via winget. Optionally silent, without an admin prompt per app. |
| **Wi-Fi rules** | Per network: mute, volume 25 %, battery saver, Bluetooth off or on. Undone when you leave. |
| **Battery** | Health, charge cycles and capacity over time (click the percentage at the top). |
| **Startup apps** | Turn programs that start with Windows on and off. |
| **Colours** | White, graphite and five soft tints; German and English. |

Everything runs locally. No data is sent anywhere; only the update check asks GitHub for the latest version (can be turned off).

### Install

1. **[Download loaleo_pc_tool.zip](https://github.com/loaxleo/loaleo_pc_tool/releases/latest/download/loaleo_pc_tool.zip)**
2. Right-click the ZIP → **Extract All**.
3. Double-click **`Install.cmd`**. If Windows shows *"Windows protected your PC"*: **More info → Run anyway**.

No questions. After a few seconds the app opens, and the ZIP and the extracted folder are deleted.
Features that need admin rights (cleanup reminder, silent app updates) are turned on in the app under **More → Automation**.

The app is **built on your PC from source** during setup (`src/App.cs`, with the C# compiler that ships with Windows). There is no ready-made .exe.

### Updates

When a new version is out, "Install …" appears at the top right. One click; settings and battery history are kept. Click the version number to check by hand.

### Keys

| Key | |
|---|---|
| **1** | Focus mode on/off |
| **2** | PC check |
| **3** | Clean up C: |
| **4** | More (settings) |
| **B** / **A** | Battery / startup apps |
| **T** / **F** | White ↔ graphite / next colour |
| **Esc** | Back / close |

### Uninstall

**Windows Settings → Apps → loaleo PC Tool → Uninstall.** If you like, battery history and settings are kept for a later install.

---

### Technical notes

| Where | What |
|---|---|
| `%LOCALAPPDATA%\Programs\loaleo PC Tool` | the app (`loaleo-pc-tool.exe`) and its scripts |
| `%LOCALAPPDATA%\loaleo PC Tool` | settings, Wi-Fi rules, battery history, error log – kept on updates |
| `%ProgramData%\loaleo PC Tool` | only with the reminder or silent updates: admin-only folder with what those tasks run, plus logs |
| Task Scheduler | `loaleo PC Tool - …` tasks, only for features you turn on |

Requirements: Windows 10 or 11, .NET Framework 4.x and Windows PowerShell 5.1 (both built in), winget for app updates.

Version: `public const string Version` in `src/App.cs`. A push with a new number builds `loaleo_pc_tool.zip`, tests install, app start, PC check and uninstall on Windows, and only then publishes the release.

Texts live in `src/lang/de.txt` and `src/lang/en.txt` – another language is just one more file.

License: MIT – see [LICENSE](LICENSE).
