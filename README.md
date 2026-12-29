# SmartByMarco - Lightweigt Screen Recorder

Portabler Bildschirmrekorder für Windows 10 und 11. Eine EXE genügt. Der Recorder bietet eine kleine Bedienleiste, frei einstellbare Aufnahmebereiche und MP4-Export in H.264 oder H.265 mit optionaler Tonspur.

**[EXE herunterladen](docs/download/SmartByMarco-Screen-Recorder-1.0.3.exe?raw=1)** · **[SHA-256](docs/download/SHA256SUMS.txt)** · [English](#english)

![Bedienleiste von SmartByMarco mit Aufnahme, Einstellungen und Sprachwechsel](docs/screenshots/toolbar.png)

## Aufnahme starten

1. **SmartByMarco-Screen-Recorder-1.0.3.exe** öffnen.
2. Unter **Einstellungen** Bildschirm, Ausschnitt, Videoformat, Audioquelle und Speicherordner wählen.
3. **Aufnahme** drücken. Mit **Stopp** oder **Strg+Umschalt+F9** beenden. Im Anschluss den angezeigten Dateinamen anklicken, um das Video im Explorer zu markieren.

| Einstellung | Möglichkeiten |
| --- | --- |
| Aufnahmebereich | Ganzer Monitor, zentriert in 16:9 oder 21:9, oder benutzerdefinierter Ausschnitt. Auf 3440 × 1440 sind zum Beispiel 1920 × 1080 mittig möglich. |
| Ausgabegröße | Originalgröße des Ausschnitts oder proportional verkleinert. |
| MP4-Export | H.264 (AVC) oder H.265 (HEVC), mit optionalem Mauszeiger. |
| Audioquelle | Eine AAC-Tonspur vom gewählten Mikrofon (auch Bluetooth) oder vom Systemton eines Ausgabegeräts. Für stumme Videos **Ohne Ton** wählen. |
| Vorschau | Dezente Abdunklung außerhalb des Ausschnitts und dunkelroter Rahmen. Die Bedienleiste und die Vorschau erscheinen nicht im Video. |
| Wasserzeichen | Eine PNG-Datei mit frei wählbarer Position und Breite. Die Vorschau zeigt sie schwach, das Video übernimmt die PNG-Transparenz. |
| Ablage und Sprache | Standardordner **Videos**, frei änderbar. Deutsch und Englisch direkt in der Bedienleiste. Die Hilfe steht in den Einstellungen. |

<details>
<summary>Screenshots der Einstellungen und Hilfe</summary>

| Einstellungen | Hilfe |
| --- | --- |
| ![Einstellungen für Ausschnitt, Codec, Audioquelle und PNG](docs/screenshots/settings-de.png) | ![Deutschsprachige Hilfe im Recorder](docs/screenshots/help-de.png) |

</details>

## System und Build

Die EXE verwendet das vorhandene Windows .NET Framework und Windows Media Foundation. Für H.265 muss auf dem System ein HEVC-Encoder verfügbar sein. Unter älteren Windows-10-Versionen blendet die App die Vorschau und Bedienleiste während der Aufnahme aus und bietet die Bedienung über das Infobereichssymbol an. Die EXE wurde auf Windows 11 getestet.

Zum Bauen unter Windows im Projektordner **PowerShell** öffnen und ausführen:

```powershell
.\build.ps1
```

Die EXE landet in **dist/**. Das Skript nutzt den Windows-.NET-Framework-Compiler und benötigt keine NuGet-Pakete. Die Einstellungen werden im lokalen Benutzerprofil gespeichert.

## English

**SmartByMarco - Lightweigt Screen Recorder** is a portable Windows 10 and 11 recorder. Choose a full display, a centered 16:9 or 21:9 crop, or a custom area. Record MP4 with H.264 or H.265, resize the output proportionally, and position an optional PNG watermark. Choose a microphone (including Bluetooth) or a playback device for one AAC audio track, or select **No audio**. Recordings go to **Videos** by default. Switch between German and English beside the close button and open **Help** in Settings.

[Download the portable EXE](docs/download/SmartByMarco-Screen-Recorder-1.0.3.exe?raw=1) · [Settings screenshot](docs/screenshots/settings-en.png) · [Help screenshot](docs/screenshots/help-en.png)

---

Erstellt von [SmartByMarco](https://smartbymarco.de/). [Buy Me a Coffee](https://buymeacoffee.com/smartbymarco)
