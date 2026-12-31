# Architect Watch

Ein Overlay für Destiny 2 unter Windows. Das Programm selbst heißt „Architect“.

- **Overlay:** Uhr, Timer, aktuelle Aktivität mit Bestzeit, Zähler für Raids und Dungeons (heute und diese Woche) und die Zeit bis zum Wochenreset. Mit der Stecknadel bleibt es immer im Vordergrund.
- **Mitspieler:** Im laufenden Raid oder Dungeon steht dort, wie oft jeder im Einsatztrupp ihn schon geschafft hat, alle Schwierigkeitsgrade zusammen. Wer seine Daten bei Bungie verbirgt, erscheint als „privat“. Namen werden nicht gespeichert.
- **Ingame-Leiste:** schmale Leiste am Bildschirmrand mit Timer, Aktivität und weiteren Infos, als Symbole mit Werten. Was sie bedeuten, steht in den Einstellungen. Mausklicks gehen hindurch. Wird die Poststelle voll, färbt sich ihr Symbol und pulsiert (braucht DIM). Die Symbole für Raid und Dungeon gehören Bungie, die App lädt sie beim ersten Start von bungie.net.
- **DIM:** Destiny Item Manager in einem eigenen Fenster und Hotkeys zum Ausrüsten von Loadouts. Das Wechseln geht nur im Orbit oder in sozialen Bereichen wie dem Turm, in Aktivitäten lässt Bungie es nicht zu.

Jede Funktion lässt sich in den Einstellungen (Zahnrad) abschalten. Dort stellst du auch Farben, Tasten und Sounds ein.

Die Spieldaten kommen aus der offiziellen Bungie-API und aus DIM.

## Herunterladen und starten

1. [Architect.zip herunterladen](https://github.com/Architect-Lio/Architect-Watch/releases/latest/download/Architect.zip) und entpacken.
2. Im entpackten Ordner `Architect.exe` starten.
3. Oben im Overlay auf das Zahnrad klicken und den eigenen Bungie-Namen im Format `Name#1234` eintragen.

Ein API-Schlüssel und .NET sind dafür nicht nötig. Windows kann beim ersten Start warnen, weil die App nicht signiert ist. Dann auf „Weitere Informationen“ und „Trotzdem ausführen“ klicken.

Für das DIM-Fenster braucht es die Microsoft Edge WebView2 Runtime, die bei Windows 11 schon dabei ist.

## Start mit Destiny 2

In den Einstellungen unter „Start & Updates“ kannst du Architect zusammen mit Destiny 2 starten und auch wieder schließen lassen. Zum Starten läuft nach der Windows-Anmeldung ein kleiner Teil von Architect unsichtbar mit. Er schaut nur in der Prozessliste nach, ob das Spiel läuft. Schalte die Funktion aus, bevor du den Ordner löschst, dann verschwindet auch der Autostart-Eintrag.

## Aktualisieren

Die App fragt beim Start und danach alle sechs Stunden auf GitHub nach einer neuen Version und zeigt dann einen Hinweis im Overlay. Ab Version 1.2.0 genügt ein Klick auf „Jetzt aktualisieren“: Architect lädt die neue Version von diesem Repo, prüft sie anhand der Prüfsumme und startet neu. Ohne Klick wird nichts geladen. Die Einstellungen bleiben erhalten, und bei einem Fehler läuft die bisherige Version weiter. Beides lässt sich in den Einstellungen abschalten.

Von Hand geht es so:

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
