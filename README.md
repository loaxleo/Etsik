<p align="center"><img src="docs/logo.png" width="96" alt="loaleo PC Tool"></p>

<h1 align="center">loaleo PC Tool</h1>

<p align="center">
Ein kleiner, ruhiger Helfer für Windows-Laptops und -PCs.<br>
A small, quiet helper for Windows laptops and PCs.<br><br>
<a href="#deutsch">Deutsch</a> · <a href="#english">English</a>
</p>

---

## Deutsch

### Was es kann

| | |
|---|---|
| **Fokusmodus** | Ein grosser Knopf: Ton aus/an mit einem Klick oder mit **Strg+Alt+M** von überall. |
| **WLAN-Regeln** | Pro Aktion WLANs auswählen: *Ton stumm*, *Lautstärke auf 25 %*, *Bluetooth aus*, *Bluetooth an*. Läuft beim Verbinden, wird beim Trennen rückgängig gemacht. Angeboten werden nur WLANs, mit denen der PC schon verbunden war. |
| **PC-Check & Updates** | Speicher, Datenträger, Arbeitsspeicher, letzter Neustart, Akku-Gesundheit und Ladezyklen, Virenschutz, Windows- und App-Updates (winget). |
| **Stille App-Updates** | Optional: alle Apps aktualisieren, ohne Admin-Abfrage für jede einzelne App. |
| **C: aufräumen** | Temp-Dateien, Update- und Shader-Caches, Browser-Caches, Windows-Datenträgerbereinigung, WinSxS – automatisch oder Schritt für Schritt. Persönliche Dateien und Downloads bleiben unberührt. |
| **Aufräum-Erinnerung** | Optional: fragt alle 28 Tage nach (oder beim nächsten Start, wenn der PC aus war). |
| **7 Farben, Deutsch & Englisch** | Himmel, Lavendel, Rosé, Sand, Salbei, Weiss, Graphit – oben links umschalten. |
| **Updates** | Neue Versionen von GitHub: automatisch, mit Hinweis oder aus. |

Alles läuft lokal. Es werden keine Daten verschickt – einzig die Update-Prüfung fragt GitHub nach der neuesten Version (abschaltbar).

### Installieren

1. Oben **Code → Download ZIP** (oder die neueste Version unter *Releases*).
2. Rechtsklick auf die ZIP-Datei → **Eigenschaften** → **Zulassen** anhaken → **OK**.
3. Rechtsklick → **Alle extrahieren**.
4. **`Install.cmd`** doppelklicken und die Fragen beantworten.
   Zeigt Windows *„Der Computer wurde durch Windows geschützt“*: **Weitere Informationen → Trotzdem ausführen**.
5. Fertig. Auf Wunsch löscht das Setup die ZIP-Datei und den entpackten Ordner selbst.

Die App wird beim Installieren **auf deinem PC aus dem Quellcode gebaut** (`src/App.cs`, mit dem C#-Compiler, der in Windows enthalten ist). Im Repository liegt keine fertige .exe.

### Bedienung

| Taste | |
|---|---|
| **1** | Fokusmodus an/aus |
| **2** | PC-Check & Updates (eigenes Fenster) |
| **3** | C: aufräumen – **A** automatisch · **S** Schritt für Schritt |
| **4** | Einstellungen |
| **T** | Weiss / Graphit |
| **F** | Nächste Farbe |
| **Esc** | Zurück / Schliessen |

Das Fenster lässt sich an jeder freien Stelle verschieben und merkt sich seine Position.

### Deinstallieren

**Windows-Einstellungen → Apps → loaleo PC Tool → Deinstallieren.** Entfernt App, Aufgaben, Verknüpfungen und Einstellungen.

---

## English

### Features

| | |
|---|---|
| **Focus mode** | One big button: mute / unmute with one click or **Ctrl+Alt+M** from anywhere. |
| **Wi-Fi rules** | Pick networks per action: *mute sound*, *volume to 25 %*, *Bluetooth off*, *Bluetooth on*. Runs when you connect, is undone when you leave. Only networks your PC has used before are offered. |
| **PC check & updates** | Storage, disks, memory, last restart, battery health and cycles, antivirus, Windows and app updates (winget). |
| **Silent app updates** | Optional: update all apps without an admin prompt for every single app. |
| **Clean up C:** | Temp files, update and shader caches, browser caches, Windows Disk Cleanup, WinSxS – automatic or step by step. Personal files and Downloads are never touched. |
| **Cleanup reminder** | Optional: asks every 28 days (or at the next start if the PC was off). |
| **7 colours, German & English** | Sky, lavender, rosé, sand, sage, white, graphite – switch at the top left. |
| **Updates** | New versions from GitHub: automatic, notify, or off. |

Everything runs locally. No data is sent anywhere – only the update check asks GitHub for the latest version (can be turned off).

### Install

1. Click **Code → Download ZIP** (or get the latest version under *Releases*).
2. Right-click the ZIP → **Properties** → tick **Unblock** → **OK**.
3. Right-click → **Extract All**.
4. Double-click **`Install.cmd`**, choose **[E] English** and answer the questions.
   If Windows shows *"Windows protected your PC"*: **More info → Run anyway**.
5. Done. If you like, setup deletes the ZIP file and the extracted folder for you.

During setup the app is **built on your PC from source** (`src/App.cs`, with the C# compiler that ships with Windows). There is no ready-made .exe in this repository.

### Keys

| Key | |
|---|---|
| **1** | Focus mode on/off |
| **2** | PC check & updates (own window) |
| **3** | Clean up C: – **A** automatic · **S** step by step |
| **4** | Settings |
| **T** | White / graphite |
| **F** | Next colour |
| **Esc** | Back / close |

Drag the window by any empty spot – it remembers where you left it.

### Uninstall

**Windows Settings → Apps → loaleo PC Tool → Uninstall.** Removes the app, its tasks, shortcuts and settings.

---

### Technical notes

| Where | What |
|---|---|
| `%LOCALAPPDATA%\Programs\loaleo PC Tool` | the app (`loaleo-pc-tool.exe`, ~50 KB) and its scripts |
| `%LOCALAPPDATA%\loaleo PC Tool` | settings (`settings.ini`), Wi-Fi rules, error log |
| `%ProgramData%\loaleo PC Tool` | only with the reminder or silent updates: admin-only folder with what those tasks run, plus logs |
| Task Scheduler | `loaleo PC Tool - …` tasks, only for features you turn on |

Requirements: Windows 10 or 11, .NET Framework 4.x (built in), Windows PowerShell 5.1 (built in), winget for app updates.

Texts live in `src/lang/de.txt` and `src/lang/en.txt` – another language is just one more file.

License: MIT – see [LICENSE](LICENSE).
