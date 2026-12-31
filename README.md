# Architect Watch

Ein Overlay für Destiny 2 unter Windows. Das Programm selbst heißt „Architect“.

- **Overlay:** Uhr, Timer, aktuelle Aktivität mit Bestzeit, Zähler für Raids und Dungeons (heute und diese Woche) und die Zeit bis zum Wochenreset. Mit der Stecknadel bleibt es immer im Vordergrund.
- **Ingame-Leiste:** schmale Leiste am Bildschirmrand mit Timer, Aktivität und weiteren Infos, als Symbole mit Werten. Was sie bedeuten, steht in den Einstellungen. Mausklicks gehen hindurch. Die Symbole für Raid und Dungeon gehören Bungie, die App lädt sie beim ersten Start von bungie.net.
- **DIM:** Destiny Item Manager in einem eigenen Fenster und Hotkeys zum Ausrüsten von Loadouts. Das Wechseln geht nur im Orbit oder in sozialen Bereichen wie dem Turm, in Aktivitäten lässt Bungie es nicht zu.

Die Spieldaten kommen aus der offiziellen Bungie-API und aus DIM.

## Herunterladen und starten

1. [Architect.zip herunterladen](https://github.com/Architect-Lio/Architect-Watch/releases/latest/download/Architect.zip) und entpacken.
2. Im entpackten Ordner `Architect.exe` starten.
3. Oben im Overlay auf das Zahnrad klicken und den eigenen Bungie-Namen im Format `Name#1234` eintragen.

Ein API-Schlüssel und .NET sind dafür nicht nötig. Windows kann beim ersten Start warnen, weil die App nicht signiert ist. Dann auf „Weitere Informationen“ und „Trotzdem ausführen“ klicken.

Für das DIM-Fenster braucht es die Microsoft Edge WebView2 Runtime, die bei Windows 11 schon dabei ist.

## Aktualisieren

Die App fragt beim Start und danach alle sechs Stunden auf GitHub nach einer neuen Version und zeigt dann einen Hinweis im Overlay. Sie lädt nichts selbst herunter. Abschalten lässt sich das in den Einstellungen mit „Nach Updates suchen“.

So bleiben deine Einstellungen erhalten:

1. Architect schließen.
2. Das neue `Architect.zip` entpacken.
3. Den Inhalt des neuen Ordners mit der `Architect.exe` in den bisherigen Ordner kopieren und die vorhandenen Dateien ersetzen.

Die Einstellungen stehen in `settings.json` neben der `Architect.exe`. Diese Datei ist im ZIP nicht enthalten und wird deshalb nicht überschrieben. Den alten Ordner also nicht vorher löschen.

## Selbst bauen: Voraussetzungen

- Windows
- [.NET 11 SDK](https://dotnet.microsoft.com/download) zum Bauen
- ein eigener Bungie-API-Schlüssel für Zähler und Aktivität

## API-Schlüssel eintragen

1. Auf <https://www.bungie.net/en/Application> eine Anwendung anlegen und den API-Schlüssel kopieren.
2. Neben `Architect.csproj` eine Datei `api-key.txt` anlegen, die nur den Schlüssel enthält.

Der Schlüssel wird beim Bauen in die App eingebettet. Wer die fertige App bekommt, kann ihn auslesen. `api-key.txt` gehört nie ins Repo. Ohne Schlüssel lässt sich die App bauen, aber Zähler und Aktivität funktionieren nicht.

## Bauen und starten

```powershell
dotnet publish Architect.csproj -c Release -o App
.\App\Architect.exe
```

Danach in den Einstellungen (Zahnrad) den Bungie-Namen im Format `Name#1234` eintragen. Die Einstellungen liegen in `App\settings.json`.

## Paket zum Weitergeben

`Weitergeben.cmd` baut `Weitergabe\Architect.zip`. Darin ist .NET schon enthalten, deine Einstellungen nicht. Das Skript braucht `api-key.txt`, und der Schlüssel steckt danach im Paket.

## Neue Version veröffentlichen

Unter „Actions“ den Workflow „Download bauen“ mit einer neuen Versionsnummer starten. Er baut das ZIP und stellt es unter „Releases“ bereit. Der Schlüssel kommt aus dem Repo-Secret `BUNGIE_API_KEY`.

## Lizenzen

Siehe [Lizenzen.txt](Lizenzen.txt) und [Lizenz-WebView2.txt](Lizenz-WebView2.txt). Architect gehört nicht zu Bungie oder DIM.
