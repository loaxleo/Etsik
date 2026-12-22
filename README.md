<p align="center"><img src="docs/logo.png" width="96" alt="Etsik"></p>

<h1 align="center">Etsik</h1>

<p align="center">
Ein kleiner, ruhiger Helfer für deine Kiste – Windows-Laptops und -PCs.<br>
<i>Etsik ist «Kiste» rückwärts.</i><br>
A small, quiet helper for Windows laptops and PCs. <i>Etsik is "Kiste" (German for box, slang for computer) backwards.</i><br><br>
<a href="https://github.com/loaxleo/Etsik/releases/latest/download/Etsik.zip"><b>Download</b></a> · <a href="#deutsch">Deutsch</a> · <a href="#english">English</a>
</p>

---

## Deutsch

### Was es kann

| | |
|---|---|
| **Fokusmodus** | Ein grosser Knopf: Ton aus und an, mit einem Klick oder mit **Strg+Alt+M** von überall. |
| **PC-Check** | Zeigt nur, was zu tun ist (C: aufräumen, App-Updates, Virenschutz, Autostart, Windows Update), und **«Alles erledigen»** macht es der Reihe nach. |
| **C: aufräumen** | Temp-Dateien, Caches (Windows, Browser, Apps), alte Update-Installer, Papierkorb, Windows-Datenträgerbereinigung, WinSxS. Automatisch, der Fortschritt läuft am Knopf mit. Persönliche Dateien und Downloads bleiben unberührt. |
| **Platzfresser** | Was sonst noch viel Platz braucht: Treiber-Dateien aller Hersteller, Installer, grosse eigene Dateien, Sicherungen, Reste gelöschter Browser. Zeigt nur an; weg kommt es einzeln und zuerst in den Papierkorb. Erscheint nach dem Aufräumen oder mit **P**. |
| **App-Updates** | Alle Programme über winget aktualisieren. Optional still, ohne Admin-Abfrage pro App. |
| **WLAN-Regeln** | Pro WLAN: Ton stumm, Lautstärke 25 %, Energiesparmodus, Bluetooth aus oder an. Wird beim Trennen rückgängig gemacht. Statt eines WLANs geht auch «Meine Zeiten». |
| **Zeiten** | Stundenplan oder Arbeitszeiten: Woche zum Ziehen (Tage als Spalten), Zeiten eintippen oder Kalender verbinden (Google, Apple, Outlook, per Abo-Link, ohne Konto). Gilt automatisch auch für [Xifez](https://github.com/loaxleo/Xifez). |
| **Akku** | Zustand, Ladezyklen und Kapazität im Verlauf (Klick auf die Prozentzahl oben). |
| **Autostart** | Programme, die mit Windows starten, ein- und ausschalten. |
| **Farben** | Weiss, Graphit und fünf sanfte Farbtöne; Deutsch und Englisch. Mit Xifez: gleiche Farbe in beiden Apps. |
| **Mit Xifez** | Auf Wunsch weckt der Fokusmodus auch [Xifez](https://github.com/loaxleo/Xifez) (Schalter unter «Mehr»). |

Alles läuft lokal. Es werden keine Daten verschickt. Die Update-Prüfung fragt GitHub nach der neuesten Version (abschaltbar), ein verbundener Kalender wird etwa stündlich abgerufen.

### Installieren

1. **[Etsik.zip herunterladen](https://github.com/loaxleo/Etsik/releases/latest/download/Etsik.zip)**
2. Rechtsklick auf die ZIP → **Alle extrahieren**.
3. **`Install.cmd`** doppelklicken. Zeigt Windows *«Der Computer wurde durch Windows geschützt»*: **Weitere Informationen → Trotzdem ausführen**.

Es kommen keine Fragen. Nach ein paar Sekunden öffnet sich die App, die ZIP-Datei und der entpackte Ordner werden gelöscht.
Was Adminrechte braucht (Aufräum-Erinnerung, stille App-Updates), schaltest du in der App unter **Mehr → Automatik** ein.

Die App wird beim Installieren **auf deinem PC aus dem Quellcode gebaut** (`src/App.cs`, mit dem C#-Compiler, der in Windows enthalten ist). Es gibt keine fertige .exe.

### Updates

Früher hiess Etsik «loaleo PC Tool». Ein installiertes loaleo PC Tool wird beim Update oder bei der Installation von Etsik übernommen: Einstellungen, WLAN-Regeln, Akku-Verlauf und Aufgaben ziehen mit, das alte Programm verschwindet.

Ist eine neue Version da, steht oben rechts «… installieren». Ein Klick genügt; Einstellungen und Akku-Verlauf bleiben erhalten. Ein Klick auf die Versionsnummer sucht von Hand.

### Tasten

| Taste | |
|---|---|
| **1** | Fokusmodus an/aus |
| **2** | PC-Check |
| **3** | C: aufräumen |
| **4** | Mehr |
| **B** / **A** | Akku / Autostart |
| **P** | Platzfresser |
| **T** / **F** | Weiss ↔ Graphit / nächste Farbe |
| **Esc** | Zurück / Schliessen |

### Deinstallieren

**Windows-Einstellungen → Apps → Etsik → Deinstallieren.** Auf Wunsch bleiben Akku-Verlauf und Einstellungen für eine spätere Installation erhalten.

---

## English

### Features

| | |
|---|---|
| **Focus mode** | One big button: sound off and on, with a click or **Ctrl+Alt+M** from anywhere. |
| **PC check** | Shows only what needs doing (clean up C:, app updates, antivirus, startup apps, Windows Update), and **"Do it all"** does it one after another. |
| **Clean up C:** | Temp files, caches (Windows, browsers, apps), old update installers, recycle bin, Windows Disk Cleanup, WinSxS. Automatic, progress shows on the knob. Personal files and Downloads are never touched. |
| **Space hogs** | What else takes a lot of room: driver files of any maker, installers, big files of your own, backups, leftovers of removed browsers. Only shows; things go one by one, into the recycle bin first. Appears after a cleanup or with **P**. |
| **App updates** | Update all programs via winget. Optionally silent, without an admin prompt per app. |
| **Wi-Fi rules** | Per network: mute, volume 25 %, battery saver, Bluetooth off or on. Undone when you leave. Instead of a network, "My times" works too. |
| **Times** | Timetable or working hours: a week to drag, or connect a calendar (Google, Apple, Outlook via subscription link, no account). Shared automatically with [Xifez](https://github.com/loaxleo/Xifez). |
| **Battery** | Health, charge cycles and capacity over time (click the percentage at the top). |
| **Startup apps** | Turn programs that start with Windows on and off. |
| **Colours** | White, graphite and five soft tints; German and English. |

Everything runs locally. No data is sent anywhere; only the update check asks GitHub for the latest version (can be turned off).

### Install

1. **[Download Etsik.zip](https://github.com/loaxleo/Etsik/releases/latest/download/Etsik.zip)**
2. Right-click the ZIP → **Extract All**.
3. Double-click **`Install.cmd`**. If Windows shows *"Windows protected your PC"*: **More info → Run anyway**.

No questions. After a few seconds the app opens, and the ZIP and the extracted folder are deleted.
Features that need admin rights (cleanup reminder, silent app updates) are turned on in the app under **More → Automation**.

The app is **built on your PC from source** during setup (`src/App.cs`, with the C# compiler that ships with Windows). There is no ready-made .exe.

### Updates

Etsik used to be called "loaleo PC Tool". An installed loaleo PC Tool is taken over: settings, Wi-Fi rules, battery history and tasks move along, the old program is removed.

When a new version is out, "Install …" appears at the top right. One click; settings and battery history are kept. Click the version number to check by hand.

### Keys

| Key | |
|---|---|
| **1** | Focus mode on/off |
| **2** | PC check |
| **3** | Clean up C: |
| **4** | More |
| **B** / **A** | Battery / startup apps |
| **P** | Space hogs |
| **T** / **F** | White ↔ graphite / next colour |
| **Esc** | Back / close |

### Uninstall

**Windows Settings → Apps → Etsik → Uninstall.** If you like, battery history and settings are kept for a later install.

---

### Technical notes

| Where | What |
|---|---|
| `%LOCALAPPDATA%\Programs\Etsik` | the app (`etsik.exe`) and its scripts |
| `%LOCALAPPDATA%\Etsik` | settings, Wi-Fi rules, battery history, error log – kept on updates |
| `%LOCALAPPDATA%\loaleo\zeiten.ini` | times shared with Xifez (week, calendar link, calendar days); `src/Zeiten.cs` is the same file in both repos |
| `%ProgramData%\Etsik` | only with the reminder or silent updates: admin-only folder with what those tasks run, plus logs |
| Task Scheduler | `Etsik - …` tasks, only for features you turn on |

Requirements: Windows 10 or 11, .NET Framework 4.x and Windows PowerShell 5.1 (both built in), winget for app updates.

Version: `public const string Version` in `src/App.cs`. A push with a new number builds `Etsik.zip`, tests on Windows the move from loaleo PC Tool, install, app start, PC check and uninstall, and only then publishes the release.

Texts live in `src/lang/de.txt` and `src/lang/en.txt` – another language is just one more file.

License: MIT – see [LICENSE](LICENSE).
