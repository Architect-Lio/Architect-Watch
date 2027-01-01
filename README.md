# Architect Watch

**English** · [Deutsch](README.de.md)

An overlay for Destiny 2 on Windows: timer, best times, raid and dungeon counter, a slim in-game bar and loadout hotkeys through Destiny Item Manager (DIM). The program itself is called "Architect". It speaks English and German.

**[Download Architect.zip](https://github.com/Architect-Lio/Architect-Watch/releases/latest/download/Architect.zip)**, unpack it and start `Architect.exe`. No API key needed.

![In-game bar with timer, current raid, best time, counters, weekly reset and clock](docs/images/bar.en.png)

<p>
  <img src="docs/images/overlay.en.png" width="300" alt="Overlay with clock, timer, current raid, fireteam clears and counters">
  <img src="docs/images/loadouts.en.png" width="440" alt="Loadout hotkeys: one key per loadout">
</p>

The pictures show the app with sample data.

## Features

- **Overlay:** clock, timer, current activity with your best time, counters for raids and dungeons (today and this week) and the time until the weekly reset. Pin it to keep it on top.
- **Automatic timer:** starts when a raid or dungeon begins and stops at the end. Bungie reports with a delay, so the timer catches up on the real start and takes over the exact duration from the result. If you use the timer yourself, it stays yours until the next activity.
- **Fireteam:** during a raid or dungeon you see how often everyone in your fireteam has cleared it, all difficulties combined. Players who hide their data at Bungie show up as "private". Names are not stored.
- **In-game bar:** a slim bar at the edge of the screen with timer, activity and more info, shown as icons with values. The settings explain the icons. Mouse clicks go through it. When your postmaster fills up, its icon changes color and pulses (needs DIM).
  During a raid or dungeon your fireteam with its clears unfolds at the bar, for the whole run or just the first 60 seconds.
  If you like, the bar shows different info in raids, in orbit and everywhere else.
- **DIM:** Destiny Item Manager in its own window, plus hotkeys to equip loadouts. Changing loadouts only works in orbit or in social spaces like the Tower, Bungie does not allow it in activities.
- **Class designs:** the colors can follow your class: Titan, Hunter or Warlock. You can change each design, and your own colors stay saved.
- **Achievements:** badges for your raids and dungeons, for example 50 clears, ten different raids or a full raid without dying. New ones appear briefly in the bar. Only real Bungie data counts, and full runs must not start at a checkpoint.
- **Friends leaderboard:** add up to ten friends by Bungie name and compare best times and clears per raid, dungeon and difficulty. It only loads when you click, the names stay on your PC, and private profiles show up as "private".
- **Your look:** the size of overlay and bar (75 to 200%), colors, keys and sounds are up to you. You see sizes and colors change right away.

Every feature can be turned off in the settings (gear icon).

<p>
  <img src="docs/images/settings.en.png" width="380" alt="Settings: language and what the overlay shows">
  <img src="docs/images/appearance.en.png" width="380" alt="Settings: size and colors">
</p>

<p>
  <img src="docs/images/achievements.en.png" width="380" alt="Achievements with progress">
  <img src="docs/images/leaderboard.en.png" width="380" alt="Friends leaderboard with best times and clears">
</p>

Game data comes from the official Bungie API and from DIM. The raid and dungeon icons belong to Bungie, the app downloads them from bungie.net on first start.

## Download and start

1. [Download Architect.zip](https://github.com/Architect-Lio/Architect-Watch/releases/latest/download/Architect.zip) and unpack it.
2. Start `Architect.exe` in the unpacked folder.
3. Click the gear icon in the overlay and enter your Bungie name in the form `Name#1234`.

You need neither an API key nor .NET. Windows may warn you on the first start because the app is not signed. Click "More info" and then "Run anyway".

The DIM window needs the Microsoft Edge WebView2 Runtime, which is already part of Windows 11.

No best time? Ad blockers in the browser do not matter, but some routers and DNS filters block `stats.bungie.net` because of its name. Allow that address, Architect reads the reports of your runs there.

## Language

Architect is German on a German Windows and English otherwise. You can choose the language yourself in the settings under "Overlay", no restart needed. Activity names from Bungie follow your choice. DIM has its own language setting.

## Memory

The overlay itself is small. DIM is a complete website in its own browser and needs far more. That is why Architect only keeps it running while you use it or have set loadout hotkeys, so that loadouts change right away. For the postmaster, vault and power numbers it starts DIM briefly about every ten minutes and closes it again. With "Load DIM only when needed" in the settings, DIM is closed even with hotkeys. The loadout then changes up to half a minute after you press the key.

## Start with Destiny 2

In the settings under "Start & updates" you can have Architect start and close together with Destiny 2. To do this, a small part of Architect runs invisibly after you sign in to Windows. It only looks at the process list to see whether the game is running. Turn the feature off before you delete the folder, that also removes the autostart entry.

## Updating

The app asks GitHub for a new version on start and then every six hours, and shows a notice in the overlay. From version 1.2.0 on, one click on "Update now" is enough: Architect downloads the new version from this repo, verifies its checksum and restarts. Nothing is downloaded without your click. Your settings are kept, and if something goes wrong the previous version keeps running. Both can be turned off in the settings.

To update by hand:

1. Close Architect.
2. Unpack the new `Architect.zip`.
3. Copy the contents of the new folder with `Architect.exe` into your existing folder and replace the files there.

Your settings are in `settings.json` next to `Architect.exe`. That file is not part of the ZIP and is therefore not overwritten. So do not delete the old folder first.

## Feedback

Something does not work, or you have an idea? In the settings under "Start & updates" and in the overlay's right-click menu you find "Report a bug" and "Suggest an idea". Both open a form on GitHub, and the app shows you beforehand what it fills in: version, Windows, which features are on and the last error, but no names and no account data. Nothing is sent until you submit the form. You need a GitHub account, and your message is public. You can also [open the forms directly](https://github.com/Architect-Lio/Architect-Watch/issues/new/choose).

## Building it yourself

You need Windows, the [.NET 11 SDK](https://dotnet.microsoft.com/download) and your own Bungie API key for counters and activity:

1. Create an application at <https://www.bungie.net/en/Application> and copy the API key.
2. Create a file `api-key.txt` next to `Architect.csproj` that contains only the key.
3. Build and start:

```powershell
dotnet publish Architect.csproj -c Release -o App
.\App\Architect.exe
```

The key is embedded into the app. It is only obfuscated: it does not appear as readable text, but anyone who knows what they are doing can still extract it. `api-key.txt` never belongs in the repo. The app also builds without a key, but counters and activity will not work.

`Weitergeben.cmd` builds `Weitergabe\Architect.zip` to pass on. It includes .NET and the key, but not your settings.

To publish a new version, run the workflow "Download bauen" under "Actions" with a new version number. It builds the ZIP and puts it under "Releases". The key comes from the repo secret `BUNGIE_API_KEY`.

All texts are in `Texts.en.resx` and `Texts.de.resx`. Both files need the same names.

## Licenses

See [Lizenzen.txt](Lizenzen.txt) and [Lizenz-WebView2.txt](Lizenz-WebView2.txt). Architect is not affiliated with Bungie or DIM.
