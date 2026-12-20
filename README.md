<div align="center">

<img src="Velocita-icon.png" width="88" alt="Velocita">

# Velocita

**Everything around racing in iRacing, in one free Windows app.**

[![Download](https://img.shields.io/github/v/release/king-tulip999/Velocita?label=Download&style=for-the-badge&color=e0157a)](https://github.com/king-tulip999/Velocita/releases/latest)
&nbsp;
[![Download for SimHub](https://img.shields.io/badge/Download-for%20SimHub-e0157a?style=for-the-badge)](https://github.com/king-tulip999/Velocita/releases/latest/download/Velocita-SimHub.zip)
&nbsp;
[![Website](https://img.shields.io/badge/Website-distrotv.pages.dev-49c8f5?style=for-the-badge)](https://distrotv.pages.dev)
&nbsp;
[![Discord](https://img.shields.io/badge/Discord-Velocita-5865f2?style=for-the-badge)](https://discord.gg/WeWs6spYep)
&nbsp;
![Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%2F%2011-2b2b3a?style=for-the-badge)
&nbsp;
![Free](https://img.shields.io/badge/Free-no%20subscription-2b2b3a?style=for-the-badge)

</div>

<br>

I got sick of paying for a handful of subscriptions just to race. So I built it myself. Now you can use it too.

See every widget and Session Stats on the **[website](https://distrotv.pages.dev)**.

> Overlays, your stats and the tools around the sim. Setting up the PC itself is **[Tecnica](https://github.com/king-tulip999/Tecnica)**. Each app works on its own.

<br>

## iRacing Overlay

32 widgets: relative, standings, head to head, fuel and strategy, delta, radar, track map, inputs, tires, weather, pit box and rejoin helpers, a G-force meter, a stream cover and more. Drag them around in the car with `Ctrl+Alt+E`, save layouts per car or track, add any widget to OBS as a browser source, or show them in your VR headset.

| Feature | What it does |
| --- | --- |
| **Pit exit** | Where a stop right now would put you, learned per track and car |
| **Strategy** | Fuel saving to skip a stop |
| **Track notes** | Notes per corner and track limits |
| **VR** | Any widget in your headset through SteamVR or OpenXR, fixed in the cockpit or following your head, placed per widget or matched to the monitor |
| **Widget editor** | Click any part of a widget to change it, drag its parts and columns into your own order, and pick when it shows |
| **Night mode** | Black widgets in one color for night racing, switched on at sunset in iRacing or by keybind |
| **Fonts and radar styles** | One font for every widget or a different one per widget, and a car radar in lanes, round on the shape of the track, or as a halo that lights toward close cars |
| **Alerts** | Fuel, pit speed, traffic, flags, incidents, track limits and weather, each with its own threshold |
| **Fuel** | Your reserve, margin and pit stop time, with every number's working shown |

### Velocita for SimHub

Already using SimHub? **[Velocita-SimHub.zip](https://github.com/king-tulip999/Velocita/releases/latest/download/Velocita-SimHub.zip)** puts every widget into SimHub as its own overlay, no Velocita needed. Unzip it, run `Install.cmd`, start SimHub and allow the Velocita plugin. The widgets are in Dash Studio → Overlays, named "Velocita - ...". It updates itself from the same releases.

## Session Stats

Your iRacing history, kept on your PC: ratings, personal bests, and lap-by-lap telemetry comparison.

| Feature | What it does |
| --- | --- |
| **Lap analysis** | Compare laps on speed, throttle, brake, steering and gear, see which corners cost the most time, then replay them side by side on the track with live inputs for every car |
| **Overview** | Your season at a glance: race-by-race results, rating changes, recent sessions, when you drive, and your cars and tracks |
| **Each session** | Finish, pace, consistency, conditions, every lap and sector, tire wear per run, and your progress at that track |

## iRacing tools

| Feature | What it does |
| --- | --- |
| **Setup Manager** | Every setup sorted by car and class, with new downloads picked up |
| **FOV calculator** | Single or triple screens, compared side by side and written straight into iRacing |
| **iRacing settings** | Every iRacing setting in plain language, searchable, with what you changed from the defaults and one-click undo |
| **iRacing keybinds** | Every in-sim keybind per profile, with what's set, missing or changed |
| **Trading Paints and Garage 61** | Start them with Velocita or when iRacing starts, and see your own paint on car pictures across the app |

## GRR League

Your league's next race, standings and results, if you race with GRR. Off unless you turn it on.

| Feature | What it does |
| --- | --- |
| **Every series** | A countdown to the next race, the schedule, your championship position and season form, the title fight and the latest results |

## Light on your PC

Measured with all six apps running side by side in the same live iRacing session for 10 minutes, each showing comparable standings or relative widgets. Every process an app starts is counted. Lower is better.

| App | CPU (average, % of one core) | Memory (average private) |
| --- | ---: | ---: |
| **Velocita 4.39** | **0.4%** | **242 MB** |
| Pacelense 0.11.2 | 2.5% | 372 MB |
| iOverlay 2.0.0.67 | 10.3% | 386 MB |
| RaceLab 8.7.2 | 22.2% | 943 MB |
| RacePulse 0.4.4 | 50.2% | 1,650 MB |
| Edge Overlays 2.0.3 | 57.5% | 851 MB |

<sub>November 22, 2026. Ryzen 7 7800X3D, Radeon RX 7900 XTX, Windows 11.</sub>

<br>

## Getting started

1. **[Download](https://github.com/king-tulip999/Velocita/releases/latest)** `Velocita.exe`.
2. Run it. Windows will say it protected your PC: click **More info → Run anyway**.
3. Pick a few options on the setup screen and click **Get started**. If it runs from Downloads, the setup screen offers to move it to its own install folder.

> [!TIP]
> Velocita doesn't need administrator rights.

> [!NOTE]
> Coming from Pit-Box? The first start copies your old settings, layouts and stats over. The old folder is left as it was.

<br>

## Questions

<details>
<summary><b>Why does Windows warn me?</b></summary>
<br>

The exe isn't code-signed (certificates cost money every year). To check your copy, compare `Get-FileHash Velocita.exe` in PowerShell with the `.sha256` file on the release page. The built-in updater checks every download's signature before installing it.
</details>

<details>
<summary><b>Is it safe with anti-cheat?</b></summary>
<br>

On a monitor nothing is injected into games: the overlays are separate click-through windows. They show over borderless and windowed games, not exclusive fullscreen.

In VR, widgets are SteamVR overlays when SteamVR is running. With any other OpenXR runtime, Velocita registers a standard OpenXR API layer that iRacing loads to draw them. The layer is only registered while **VR widgets** is on and iRacing is running, and only acts in iRacing.
</details>

<details>
<summary><b>What does it send online?</b></summary>
<br>

An update check against GitHub releases (if you leave it on) and the GRR feed if you show that page. No accounts, no telemetry. Your stats stay on your PC.
</details>

<details>
<summary><b>What does it change on my PC?</b></summary>
<br>

Only what you set up. Velocita backs up iRacing files before changing them.
</details>

<details>
<summary><b>How do updates work?</b></summary>
<br>

Velocita checks for updates in Settings → Updates. **Install and restart** downloads, verifies and swaps the exe. Your settings are kept.
</details>

<details>
<summary><b>How do I uninstall?</b></summary>
<br>

1. Turn off **Start with Windows**.
2. Quit from the tray.
3. Delete `Velocita.exe` and `%APPDATA%\Velocita`.
4. Velocita for SimHub: delete `Velocita.SimHub.Plugin.dll` and `VelocitaSimHub.exe` from the SimHub folder, and `%APPDATA%\Velocita SimHub`.
</details>

<details>
<summary><b>Credits</b></summary>
<br>

| What | Used for | License |
| --- | --- | --- |
| [.NET, WPF and Windows Forms](https://github.com/dotnet) (Microsoft) | The app framework | MIT |
| [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | Hardware sensors (in the shared code) | MPL 2.0 |
| [Lucide](https://lucide.dev) | Icons (some adapted) | ISC |
| [Saira](https://github.com/Omnibus-Type/Saira) by Omnibus-Type | The app font, wordmark and the iRacing Overlay's numbers | SIL Open Font License 1.1 |
| [SIMRacingApps](https://github.com/SIMRacingApps/SIMRacingAppsServer) by Jeffrey Gilliam | Track centerline and pit lane routes for Session Stats' track maps | Apache 2.0 |
| [Lovely Car Data](https://github.com/Lovely-Sim-Racing/lovely-car-data) by Lovely Sim Racing, ATSR and Gomez Sim Industries | Each car's RPM lights in the iRacing Overlay (the iRacing cars, repacked into one file) | [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/) |
| Track map drawings by [iRacing](https://www.iracing.com), collected in [racing-track-maps-vector](https://github.com/meowmachine/racing-track-maps-vector) by meowmachine | Track maps for Session Stats and the iRacing Overlay | © iRacing.com Motorsport Simulations, LLC |

Full license texts ship with the components (for example `NOTICES.md` inside the track map library and `Saira-OFL.txt` beside the fonts). Thanks to the [GRR League](https://www.grassrootsracing.org) for letting Velocita use its site data and logo.
</details>

<br>

<sub>iRacing is a trademark of iRacing.com Motorsport Simulations, LLC. SimHub, Trading Paints and Garage 61 belong to their owners. Velocita isn't affiliated with or endorsed by any of them.</sub>
