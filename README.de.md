# Architect Watch

[English](README.md) · **Deutsch**

Ein Overlay für Destiny 2 unter Windows: Timer, Bestzeiten, Zähler für Raids und Dungeons, eine schmale Ingame-Leiste und Loadout-Hotkeys über Destiny Item Manager (DIM). Das Programm selbst heißt „Architect“. Es spricht Deutsch und Englisch.

**[Architect.zip herunterladen](https://github.com/Architect-Lio/Architect-Watch/releases/latest/download/Architect.zip)**, entpacken und `Architect.exe` starten. Ein API-Schlüssel ist nicht nötig.

![Ingame-Leiste mit Timer, laufendem Raid, Bestzeit, Zählern, Wochenreset und Uhr](docs/images/bar.de.png)

<p>
  <img src="docs/images/overlay.de.png" width="300" alt="Overlay mit Uhr, Timer, laufendem Raid, Abschlüssen der Mitspieler und Zählern">
  <img src="docs/images/loadouts.de.png" width="440" alt="Loadout-Hotkeys: eine Taste je Loadout">
</p>

Die Bilder zeigen die App mit Beispieldaten.

## Funktionen

- **Overlay:** Uhr, Timer, aktuelle Aktivität mit Bestzeit, Zähler für Raids und Dungeons (heute und diese Woche) und die Zeit bis zum Wochenreset. Mit der Stecknadel bleibt es immer im Vordergrund.
- **Automatischer Timer:** startet, wenn ein Raid oder Dungeon beginnt, und stoppt am Ende. Bungie meldet das verzögert, deshalb holt der Timer den echten Beginn nach und übernimmt am Ende die genaue Dauer aus dem Ergebnis. Bedienst du ihn selbst, bleibt er bis zur nächsten Aktivität bei dir.
- **Mitspieler:** Im laufenden Raid oder Dungeon steht dort, wie oft jeder im Einsatztrupp ihn schon geschafft hat, alle Schwierigkeitsgrade zusammen. Wer seine Daten bei Bungie verbirgt, erscheint als „privat“. Namen werden nicht gespeichert.
- **Ingame-Leiste:** schmale Leiste am Bildschirmrand mit Timer, Aktivität und weiteren Infos, als Symbole mit Werten. Was sie bedeuten, steht in den Einstellungen. Mausklicks gehen hindurch. Wird die Poststelle voll, färbt sich ihr Symbol und pulsiert (braucht DIM).
  Im Raid oder Dungeon klappt an der Leiste dein Einsatztrupp mit Abschlüssen auf, den ganzen Run oder nur die ersten 60 Sekunden.
  Auf Wunsch zeigt sie im Raid andere Infos als im Orbit und in übrigen Aktivitäten.
- **DIM:** Destiny Item Manager in einem eigenen Fenster und Hotkeys zum Ausrüsten von Loadouts. Das Wechseln geht nur im Orbit oder in sozialen Bereichen wie dem Turm, in Aktivitäten lässt Bungie es nicht zu.
- **Klassen-Designs:** Die Farben können mit deiner Klasse wechseln: Titan, Jäger oder Warlock. Jedes Design lässt sich anpassen, und deine eigenen Farben bleiben gespeichert.
- **Erfolge:** Abzeichen für deine Raids und Dungeons, zum Beispiel für 50 Abschlüsse, zehn verschiedene Raids oder einen ganzen Raid ohne Tod. Neue erscheinen kurz in der Leiste. Es zählen nur echte Daten von Bungie, und ganze Runs dürfen nicht an einem Checkpoint beginnen.
- **Freunde-Rangliste:** Trag bis zu zehn Freunde mit ihrem Bungie-Namen ein und vergleicht Bestzeiten und Abschlüsse je Raid, Dungeon und Schwierigkeitsgrad. Geladen wird nur auf Klick, die Namen bleiben auf deinem PC, und verborgene Profile erscheinen als „privat“.
- **Dein Aussehen:** Die Größe von Overlay und Leiste (75 bis 200 %), Farben, Tasten und Sounds stellst du selbst ein. Größe und Farben siehst du dabei sofort.

Jede Funktion lässt sich in den Einstellungen (Zahnrad) abschalten.

<p>
  <img src="docs/images/settings.de.png" width="380" alt="Einstellungen: Sprache und was das Overlay zeigt">
  <img src="docs/images/appearance.de.png" width="380" alt="Einstellungen: Größe und Farben">
</p>

<p>
  <img src="docs/images/achievements.de.png" width="380" alt="Erfolge mit Fortschritt">
  <img src="docs/images/leaderboard.de.png" width="380" alt="Freunde-Rangliste mit Bestzeiten und Abschlüssen">
</p>

Die Spieldaten kommen aus der offiziellen Bungie-API und aus DIM. Die Symbole für Raid und Dungeon gehören Bungie, die App lädt sie beim ersten Start von bungie.net.

## Herunterladen und starten

1. [Architect.zip herunterladen](https://github.com/Architect-Lio/Architect-Watch/releases/latest/download/Architect.zip) und entpacken.
2. Im entpackten Ordner `Architect.exe` starten.
3. Oben im Overlay auf das Zahnrad klicken und den eigenen Bungie-Namen im Format `Name#1234` eintragen.

Ein API-Schlüssel und .NET sind dafür nicht nötig. Windows kann beim ersten Start warnen, weil die App nicht signiert ist. Dann auf „Weitere Informationen“ und „Trotzdem ausführen“ klicken.

Für das DIM-Fenster braucht es die Microsoft Edge WebView2 Runtime, die bei Windows 11 schon dabei ist.

Keine Bestzeit? Werbeblocker im Browser spielen keine Rolle, aber manche Router und DNS-Filter sperren `stats.bungie.net` wegen des Namens. Gib die Adresse dort frei, denn von ihr liest Architect die Berichte deiner Runs.

## Sprache

Auf einem deutschen Windows ist Architect deutsch, sonst englisch. In den Einstellungen unter „Overlay“ wählst du die Sprache auch selbst, ohne Neustart. Die Namen der Aktivitäten von Bungie richten sich danach. DIM hat eine eigene Einstellung für die Sprache.

## Arbeitsspeicher

Das Overlay selbst ist klein. DIM ist eine ganze Webseite in einem eigenen Browser und braucht viel mehr. Deshalb läuft es nur, solange du es benutzt oder Loadout-Hotkeys vergeben hast, damit Loadouts sofort wechseln. Für die Zahlen zu Poststelle, Tresor und Power startet Architect DIM etwa alle zehn Minuten kurz und beendet es wieder. Mit „DIM sparsam laden“ in den Einstellungen wird DIM auch trotz Hotkeys beendet. Das Loadout wechselt dann bis zu eine halbe Minute nach dem Tastendruck.

## Start mit Destiny 2

In den Einstellungen unter „Start & Updates“ kannst du Architect zusammen mit Destiny 2 starten und auch wieder schließen lassen. Zum Starten läuft nach der Windows-Anmeldung ein kleiner Teil von Architect unsichtbar mit. Er schaut nur in der Prozessliste nach, ob das Spiel läuft. Schalte die Funktion aus, bevor du den Ordner löschst, dann verschwindet auch der Autostart-Eintrag.

## Aktualisieren

Die App fragt beim Start und danach alle sechs Stunden auf GitHub nach einer neuen Version und zeigt dann einen Hinweis im Overlay. Ab Version 1.2.0 genügt ein Klick auf „Jetzt aktualisieren“: Architect lädt die neue Version von diesem Repo, prüft sie anhand der Prüfsumme und startet neu. Ohne Klick wird nichts geladen. Die Einstellungen bleiben erhalten, und bei einem Fehler läuft die bisherige Version weiter. Beides lässt sich in den Einstellungen abschalten.

Von Hand geht es so:

1. Architect schließen.
2. Das neue `Architect.zip` entpacken.
3. Den Inhalt des neuen Ordners mit der `Architect.exe` in den bisherigen Ordner kopieren und die vorhandenen Dateien ersetzen.

Die Einstellungen stehen in `settings.json` neben der `Architect.exe`. Diese Datei ist im ZIP nicht enthalten und wird deshalb nicht überschrieben. Den alten Ordner also nicht vorher löschen.

## Feedback

Etwas geht nicht, oder du hast eine Idee? In den Einstellungen unter „Start & Updates“ und im Rechtsklick-Menü des Overlays findest du „Fehler melden“ und „Wunsch vorschlagen“. Beides öffnet ein Formular auf GitHub, und die App zeigt dir vorher, was sie dort einträgt: Version, Windows, welche Funktionen an sind und den letzten Fehler, aber keine Namen und keine Kontodaten. Abgeschickt wird erst, wenn du das Formular absendest. Du brauchst ein GitHub-Konto, und deine Nachricht ist öffentlich. Du kannst die Formulare auch [direkt öffnen](https://github.com/Architect-Lio/Architect-Watch/issues/new/choose).

## Selbst bauen

Nötig sind Windows, das [.NET 11 SDK](https://dotnet.microsoft.com/download) und ein eigener Bungie-API-Schlüssel für Zähler und Aktivität:

1. Auf <https://www.bungie.net/en/Application> eine Anwendung anlegen und den API-Schlüssel kopieren.
2. Neben `Architect.csproj` eine Datei `api-key.txt` anlegen, die nur den Schlüssel enthält.
3. Bauen und starten:

```powershell
dotnet publish Architect.csproj -c Release -o App
.\App\Architect.exe
```

Der Schlüssel wird in die App eingebettet. Er ist nur verschleiert: Er steht nicht als lesbarer Text in der Datei, aber wer sich auskennt, kann ihn weiter auslesen. `api-key.txt` gehört nie ins Repo. Ohne Schlüssel lässt sich die App bauen, aber Zähler und Aktivität funktionieren nicht.

`Weitergeben.cmd` baut `Weitergabe\Architect.zip` zum Weitergeben. Darin stecken .NET und der Schlüssel, aber nicht deine Einstellungen.

Für eine neue Version unter „Actions“ den Workflow „Download bauen“ mit einer neuen Versionsnummer starten. Er baut das ZIP und stellt es unter „Releases“ bereit. Der Schlüssel kommt aus dem Repo-Secret `BUNGIE_API_KEY`.

Alle Texte stehen in `Texts.de.resx` und `Texts.en.resx`. Beide Dateien brauchen dieselben Namen.

## Lizenzen

Siehe [Lizenzen.txt](Lizenzen.txt) und [Lizenz-WebView2.txt](Lizenz-WebView2.txt). Architect gehört nicht zu Bungie oder DIM.
