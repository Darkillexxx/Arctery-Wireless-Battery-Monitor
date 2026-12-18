<p align="center">
  <img src="assets/logo.png" width="96" alt="Arctery logo">
</p>

<h1 align="center">Arctery</h1>

<p align="center">
  See the battery level of your wireless mouse, keyboard, headset or controller next to the Windows clock.
</p>

<p align="center">
  <img src="docs/taskbar.png" alt="Arctery on the Windows taskbar: mouse 72 %, headset 25 %" width="640">
</p>

<p align="center">
  <b><a href="../../releases/latest">Download for Windows 10 and 11</a></b> · no installer, about 1 MB
</p>

## Works with

| Devices | What it needs |
|---|---|
| Bluetooth mice, keyboards, earbuds, headphones and gamepads of any brand, if Windows Settings shows their battery | Nothing, built in |
| Headsets with a USB receiver by Audeze, Corsair, HyperX, Jabra, Lenovo, Logitech, Plantronics, Sony, SteelSeries and others | The free [HeadsetControl](https://github.com/Sapd/HeadsetControl), set up from Arctery's settings |
| USB devices that report their battery through standard HID reports | Nothing, built in |
| Xbox controllers and controllers that work like one | Nothing, built in |
| PlayStation DualSense and DualSense Edge, over USB or Bluetooth | Nothing, built in |
| Logitech G mice, keyboards and headsets | G HUB running |
| Razer mice, keyboards and headsets | Synapse 3 or 4 running |

Your device is not listed? See [what to do](#my-device-is-not-shown).

## What it does

- Shows an icon, the percent and a charge bar for each device on the taskbar. You can move the bar along the taskbar
  or use tray icons instead.
- Notifies you when a battery drops to 20 % and to 5 %, and when a device is charged to the level you pick
  (80 to 100 %). While something runs full screen, such as a game or a presentation, notifications wait until you are back.
- Keeps a 24 hour and 7 day history: how much was used, how long it charged, when it was last charged.
- Estimates how many hours of use a battery has left once there is enough history for that device. The rate is
  measured over the last week and counts only the time the device is connected, so sleep does not skew it.
- Lets you pick an icon for each device from about 170, or use your own text or picture, and choose its color.
- Saves settings, device names, icons and battery history to one file and restores them, to move to another PC or
  after reinstalling Windows (Settings → General → Files).
- Interface in 20 languages, with keyboard navigation and screen reader labels.
- Updates itself: when a new version is out, Settings → About and the tray menu offer it, and one click installs it
  and restarts Arctery.
- No account, no telemetry. The only connection it makes is the update check on GitHub, twice a day, which you
  can turn off in General. Settings and history stay in `%APPDATA%\Arctery`.

<p align="center">
  <img src="docs/flyout.png" alt="Quick overview of all devices" width="380">
  &nbsp;
  <img src="docs/chart.png" alt="Battery usage for the last 24 hours" width="420">
</p>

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

Click the bar for a quick overview, double-click it for settings. To remove Arctery, run `uninstall.cmd` from its
folder, then delete that folder. `uninstall.cmd` stops Arctery and removes it from startup and the Start menu.
Settings and history stay in `%APPDATA%\Arctery`.

## FAQ

<details>
<summary><b>My device is not shown</b></summary>

<a name="my-device-is-not-shown"></a>
- **A headset with a USB receiver:** open Settings → General → Data sources and click **Download** next to
  "Headsets with a receiver". Put `headsetcontrol.exe` into the folder that opens. Arctery finds it within a minute.
- **Bluetooth:** if Windows Settings → Bluetooth & devices shows no battery for it, the device does not report one.
- **A budget mouse or keyboard with its own receiver:** many of them use a private protocol, and some never send
  the battery at all. Open Settings → About → **Create report** and attach the file to a
  [new issue](../../issues/new) with the device name. The report lists what Windows knows about your devices
  (no serial numbers or Bluetooth addresses), which is what's needed to add support.
- **Logitech or Razer:** G HUB or Synapse has to be installed and running.
</details>

<details>
<summary><b>How much does it use?</b></summary>

On the developer's PC with three devices it uses about 37 MB of memory and stays near 0 % CPU (Settings → About
shows the current numbers on yours). The bar is redrawn only when a value changes, and the charging animation runs
only while something charges.
</details>

<details>
<summary><b>Why is the Xbox controller always at 5, 20, 60 or 100 %?</b></summary>

Xbox controllers report four levels (empty, low, medium, full), not an exact percent. Arctery shows them as
these four values so the low and critical notifications still come at the right time.
</details>

## How it reads batteries

| Source | How | Updates |
|---|---|---|
| Bluetooth | Windows device properties, the battery shown in Settings → Bluetooth & devices | about once a minute |
| USB devices | Standard HID usages: Battery Strength (Generic Device Controls) or Absolute State Of Charge and Remaining Capacity (Battery System). Devices another source covers and Bluetooth devices are skipped, so nothing shows twice | every 30 to 60 seconds |
| Headsets | `headsetcontrol -b -o json`, run hidden. HeadsetControl is a separate GPL program and is not included; Arctery only runs it when you have it | every minute |
| Xbox | XInput battery information | every 30 seconds |
| DualSense | HID input and feature reports, USB and Bluetooth | every 15 seconds |
| Logitech | G HUB's local websocket (`ws://127.0.0.1:9010`), the same channel the G HUB window uses | instantly |
| Razer | Synapse log files; charges from while Arctery was not running are imported from them | within seconds |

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

