<p align="center">
  <img src="assets/logo.png" width="104" alt="Arctery logo">
</p>

<h1 align="center">Arctery</h1>

<p align="center">
  <b>Wireless device battery monitor for Windows.</b><br>
  The charge of your mouse, keyboard, headset and controller, right on the taskbar.
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/badge/Download-for%20Windows-2f81f7?style=for-the-badge&logo=windows&logoColor=white" alt="Download for Windows"></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/size-under%201%20MB-3fb950" alt="Under 1 MB">
  <img src="https://img.shields.io/badge/languages-20-8957e5" alt="20 languages">
  <img src="https://img.shields.io/badge/license-MIT-lightgrey" alt="MIT license">
</p>

<p align="center">
  <img src="docs/taskbar.png" alt="Arctery on the Windows taskbar: mouse 72 %, headset 25 %" width="640">
</p>

No more guessing when your mouse is about to die in the middle of a match. Arctery puts a small battery bar
for every wireless device next to the clock, warns you before a battery runs out, tells you when it is charged,
and keeps a history so you can see how long a charge really lasts.

<p align="center">
  <img src="docs/flyout.png" alt="Quick overview of all devices" width="380">
  &nbsp;
  <img src="docs/chart.png" alt="Battery usage for the last 24 hours" width="420">
</p>

## Works with

| | Devices | How Arctery reads them |
|---|---|---|
| 🖱️ | **Logitech G** mice, keyboards, headsets | through G HUB, updates instantly |
| 🐍 | **Razer** mice, keyboards, headsets | through Synapse 3 and 4 |
| 🎮 | **PlayStation DualSense** and DualSense Edge | directly, over USB or Bluetooth |
| 🎮 | **Xbox controllers** and controllers that work like one | through Windows |
| 🎧 | **Wireless headsets** by SteelSeries, HyperX, Corsair, Sony, Jabra, Audeze, Lenovo, Plantronics and more | with the free [HeadsetControl](https://github.com/Sapd/HeadsetControl), one click to set up |
| 📡 | **Any Bluetooth device** whose battery Windows knows (earbuds, mice, keyboards, gamepads) | through Windows |
| 🔌 | **Other USB receivers** that report the battery the standard way | directly |

Your device is not listed? See [what to do](#my-device-is-not-shown).

## Features

- **Taskbar bar** with an icon, the percent and a charge bar for each device. Drag it wherever you like on the taskbar,
  or use tray icons instead.
- **Notifications** when a battery is low (20 %), critical (5 %) and charged. Pick your own charge limit from
  80 to 100 % to keep the battery healthy. While a game or a presentation runs full screen, notifications wait
  until you are back.
- **Battery history** for the last 24 hours and 7 days: how much was used, how long it charged, when it was last charged.
- **Time left** estimate for every device, learned from how you actually use it.
- **Make it yours:** about 170 icons or your own text or picture, icon colors, the size and look of the bar,
  three battery colors like on a phone.
- **20 languages**, dark interface, keyboard navigation, screen reader labels.
- **Light:** under 1 MB, no installer needed, almost no CPU. The bar redraws only when a value changes.
- **Private:** no internet, no account, no telemetry. Everything stays on your PC.

<p align="center">
  <img src="docs/devices.png" alt="Devices page: icon, color and name of every device" width="820">
</p>

<p align="center">
  <img src="docs/notifications.png" alt="Low, critical and charged notifications" width="380">
  &nbsp;
  <img src="docs/chart-week.png" alt="Battery used per day over the last 7 days" width="420">
</p>

<p align="center">
  <img src="docs/tray-icons.png" alt="Tray icon styles" width="820">
</p>

## Install

1. Download `Arctery-<version>.zip` from [Releases](../../releases/latest).
2. Unzip it to a folder that stays, for example `Documents\Arctery`.
3. Run `Arctery.exe`. Its window opens, and from then on it starts with Windows.

Windows 10 or 11 is all it needs (.NET Framework 4.8 is built into Windows).

The exe is not code signed yet, so Windows SmartScreen may warn about it the first time: click **More info**,
then **Run anyway**. Every release lists the SHA-256 of the zip, and the whole source is here, built by GitHub
Actions.

Click the bar for a quick overview, double-click it for settings. To remove Arctery, run `uninstall.cmd` from the zip,
or turn off "Start with Windows" and delete the folder.

## FAQ

<details>
<summary><b>My device is not shown</b></summary>

<a name="my-device-is-not-shown"></a>
- **Logitech or Razer:** G HUB or Synapse has to be installed and running.
- **A headset with a USB receiver:** open Settings → General → Data sources and click **Download** next to
  "Headsets with a receiver". Put `headsetcontrol.exe` into the folder that opens. Arctery finds it within a minute.
- **Bluetooth:** if Windows Settings → Bluetooth & devices shows no battery for it, the device does not report one.
- **A budget mouse or keyboard with its own receiver:** many of them use a private protocol, and some never send
  the battery at all. [Open an issue](../../issues/new) with the device name and the vendor and product id from
  Device Manager (Properties → Details → Hardware Ids). Support for more devices is added from such reports.
</details>

<details>
<summary><b>Does it slow down games?</b></summary>

No. The bar is redrawn only when a value changes. The charging animation runs only while something charges and
pauses during full-screen games. Logitech and Razer push their changes; everything else is checked about once
a minute on one background thread.
</details>

<details>
<summary><b>Does it send anything anywhere?</b></summary>

No. Arctery has no internet access, no account and no telemetry. It talks only to programs on your own PC.
Settings, history and the log are in `%APPDATA%\Arctery`.
</details>

<details>
<summary><b>Why is the Xbox controller always at 5, 20, 60 or 100 %?</b></summary>

Xbox controllers report four levels (empty, low, medium, full), not an exact percent. Arctery shows them as
these four values so the low and critical notifications still come at the right time.
</details>

## How it reads batteries

| Source | How | Updates |
|---|---|---|
| Logitech | G HUB's local websocket (`ws://127.0.0.1:9010`), the same channel the G HUB window uses | instantly |
| Razer | Synapse log files; charges from while Arctery was not running are imported from them | within seconds |
| DualSense | HID input and feature reports, USB and Bluetooth | every 15 seconds |
| Bluetooth | Windows device properties, the battery shown in Settings → Bluetooth & devices | about once a minute |
| Xbox | XInput battery information | every 30 seconds |
| USB receivers | Standard HID usages: Battery Strength (Generic Device Controls) or Absolute State Of Charge and Remaining Capacity (Battery System). Devices another source covers and Bluetooth devices are skipped, so nothing shows twice | every 30 to 60 seconds |
| Headsets | `headsetcontrol -b -o json`, run hidden. HeadsetControl is a separate GPL program and is not included; Arctery only runs it when you have it | every minute |

A glitch filter ignores readings that jump by more than a percent and do not hold for 15 seconds
(some receivers briefly report 100 % right after the cable is pulled).

## Build from source

`install.cmd` builds Arctery with the C# compiler that ships with Windows (no SDK needed), installs it to
`%LOCALAPPDATA%\Programs\Arctery`, adds it to the Start menu and starts it. `build.cmd` only compiles
`bin\Arctery.exe`; compiler errors go to `bin\build.log`.

```
src/
  App/           lifetime, tray icons, menus, notifications, self-diagnostics
  Core/          device store, settings, history, polling, JSON helpers, logging
  Providers/     G HUB, Synapse, DualSense, Bluetooth, Xbox, USB HID battery, HeadsetControl
  Interop/       Win32, SetupAPI, HID and XInput declarations
  Rendering/     taskbar bar and tray icon drawing, icon library
  Taskbar/       the bar embedded into the Windows taskbar, its tooltip
  UI/            settings window, quick overview, notifications, controls, theme
  Localization/  generated interface strings (L.g.cs)
assets/          app icon, logo, compressed icon gallery, all built into the exe
tools/           strings (i18n_table.txt, gen_l.py), icons (icons.txt, gen_icons.py), lint.py
```

- Interface strings live in `tools/i18n_table.txt`; after editing it run `python tools/gen_l.py`.
- To add gallery icons, list them in `tools/icons.txt` and run `python tools/gen_icons.py <node_modules>`.
- Run `python tools/lint.py` before a pull request: it checks all 20 languages, the icon ids and the version.
- `dev-watch.cmd` starts a hidden helper for quick iterations: whenever `deploy.request` appears in the project
  folder, it rebuilds and reinstalls Arctery quietly (log in `bin\deploy.log`).

Translations and device reports are very welcome.

## License

[MIT](LICENSE). Icons come from Material Symbols (Apache 2.0), Phosphor (MIT), Fluent UI System Icons (MIT),
Material Design Icons by Pictogrammers (Apache 2.0), Lucide (ISC) and Tabler Icons (MIT). Full license texts are in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and inside the app (Settings → About).

All product and company names are trademarks of their respective owners. Arctery is an independent project, not
affiliated with or endorsed by any of them; the names only say which devices and software Arctery works with.

*Arctery* = arc + battery: the icon is a charge gauge whose arcs fill up like the batteries of your devices.
