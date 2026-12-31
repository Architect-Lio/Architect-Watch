# Architect Watch

Ein Overlay für Destiny 2 unter Windows. Das Programm selbst heißt „Architect“.

- **Overlay:** Uhr, Timer, aktuelle Aktivität mit Bestzeit, Zähler für Raids und Dungeons (heute und diese Woche) und die Zeit bis zum Wochenreset. Mit der Stecknadel bleibt es immer im Vordergrund.
- **Ingame-Leiste:** schmale Leiste am Bildschirmrand mit Timer, Aktivität und weiteren Infos. Mausklicks gehen hindurch.
- **DIM:** Destiny Item Manager in einem eigenen Fenster und Hotkeys zum Ausrüsten von Loadouts.

Die Spieldaten kommen aus der offiziellen Bungie-API und aus DIM.

## Voraussetzungen

- Windows
- [.NET 11 SDK](https://dotnet.microsoft.com/download) zum Bauen
- Microsoft Edge WebView2 Runtime für das DIM-Fenster (bei Windows 11 schon dabei)
- ein eigener Bungie-API-Schlüssel für Zähler und Aktivität

## API-Schlüssel eintragen

1. Auf <https://www.bungie.net/en/Application> eine Anwendung anlegen und den API-Schlüssel kopieren.
2. Neben `Architect.csproj` eine Datei `api-key.txt` anlegen, die nur den Schlüssel enthält.

Der Schlüssel wird beim Bauen in die App eingebettet. Wer die fertige App bekommt, kann ihn auslesen. `api-key.txt` und die fertige App gehören deshalb nicht ins Repo. Ohne Schlüssel lässt sich die App bauen, aber Zähler und Aktivität funktionieren nicht.

## Bauen und starten

```powershell
dotnet publish Architect.csproj -c Release -o App
.\App\Architect.exe
```

Danach in den Einstellungen (Zahnrad) den Bungie-Namen im Format `Name#1234` eintragen. Die Einstellungen liegen in `App\settings.json`.

## Paket zum Weitergeben

`Weitergeben.cmd` baut `Weitergabe\Architect.zip`. Darin ist .NET schon enthalten, deine Einstellungen nicht. Das Skript braucht `api-key.txt`, und der Schlüssel steckt danach im Paket.

## Lizenzen

Siehe [Lizenzen.txt](Lizenzen.txt) und [Lizenz-WebView2.txt](Lizenz-WebView2.txt). Architect gehört nicht zu Bungie oder DIM.
