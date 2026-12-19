# Arctery: notes for Claude

Arctery is a Windows taskbar and tray app that shows the battery of wireless mice, keyboards, headsets and
controllers. This file carries over what was agreed with the owner while building it, so a new session can continue
without asking again.

## Working with the owner

- Answer in **Russian**, short and plain. The owner tests on real hardware and sends screenshots; act on them.
- Do the work, then say in a few lines what changed and what the owner has to click (release, restart). No long recaps.
- Never take over the screen without asking. Prefer things that run in the background.
- Before showing UI changes, check them visually when possible (see "Seeing the UI").
- Ask only when a choice is really the owner's (removing a feature, naming, publishing).

## Product rules the owner set (do not undo them)

- **UI text, all 20 languages, Apple style:** only commas and periods. No em or en dashes, no parentheses, no middle dots,
  no slashes between words. Sentence case. Placeholders `{0}` stay as they are.
- **No brand in front.** Generic sources first (Bluetooth, USB, Xbox, DualSense), Logitech and Razer last. No brand
  names in UI text except a source's own name. The trademark notice stays generic.
- **Battery colors:** red at 20 % and below, yellow at 30 % and below, green above (like phones). Fixed alerts at
  20 % (low) and 5 % (critical). The "charged" notification level is chosen 80 to 100 % in steps of 5; it only
  notifies, it does not stop charging, so never call it a "charge limit".
- **Language list:** names in their own language, no flags, even columns.
- **Sidebar:** Devices, Taskbar, Notifications, General at the top. About and "Check for updates" at the bottom,
  aligned like the other items. "Connected: N" with a green dot under the app name.
- **Updates:** "Check for updates" item turns green "Download latest version" when a release is out; one click installs
  and restarts. A notification is shown once per version.
- **README:** factual, no slogans, no emoji columns, no badges. Screenshots are real (docs/*.png).
- Charts follow the iOS battery chart: hourly bars, grey on battery, green while charging with a green strip and bolt,
  red when low.

## Build and check

- C# **5** only (no `$"..."` strings, no `?.`, no expression-bodied members; lambdas are fine): it is built with the compiler that ships with Windows,
  `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, targeting .NET Framework 4.x. No SDK, no NuGet.
- `build.cmd` builds `bin\Arctery.exe` (errors in `bin\build.log`).
- `install.cmd` builds, installs to `%LOCALAPPDATA%\Programs\Arctery`, adds the Start menu entry and starts it.
  `install.cmd quiet` does the same without opening the window.
- `python tools/lint.py` must pass before every commit: all 20 languages present, placeholders match, no unused keys,
  every icon id used in `src` exists in `assets/icons.dat`, version consistent.
- CI (`.github/workflows/build.yml`) runs lint and the build on every push and makes `Arctery-<version>.zip` and its
  `.sha256`. On a published GitHub release it attaches both to the release.

## Strings

- All interface text is in `tools/i18n_table.txt`, one key per line:
  `key | en | ar | cs | de | es | fr | he | hu | it | ko | nl | pl | pt | ro | ru | sr | sv | tr | uk | zh`.
- After editing it run `python tools/gen_l.py` (writes `src/Localization/L.g.cs`). Use `L.T("key")` and
  `L.F("key", args)`. Numbers and dates go through `L.Culture` / `L.Num` (the UI language, not the system one).
- Never leave a key in English only; write all 20.

## Icons

- `assets/icons.dat` is raw deflate of lines `id<TAB>S <path>` (stroke), `id<TAB>F <path>` (fill) or
  `id<TAB>E <path>` (fill, even-odd), 24x24 box, path commands M L C Z only (arcs converted to cubics).
- `tools/gen_icons.py <node_modules>` regenerates it (and `src/Rendering/IconSet.g.cs`, the picker groups from
  `tools/icons.txt`) from the icon packages; a single missing UI icon can also be
  appended by hand (decompress, add the line, compress with raw deflate, level 9).

## Releasing a version

1. Bump the version in three places in `src/AssemblyInfo.cs` (Version, FileVersion, InformationalVersion) and in
   `src/app.manifest`. `lint.py` checks they match.
2. Commit, push to `main`, wait for CI to pass.
3. The owner creates the GitHub release: tag `vX.Y.Z`, title `Arctery X.Y.Z`, short English notes. Give him that text.
4. CI attaches the zip a few minutes later. Installed copies (4.3 and newer) find it themselves: `src/App/Updater.cs`
   asks `api.github.com/repos/Darkillexxx/Arctery-Wireless-Battery-Monitor/releases/latest` 8 s after start and every
   12 h, downloads the zip, checks the SHA-256, renames the running exe to `.old`, writes the new one, starts it with
   `--updated --wait <pid>` and exits.

Last released: **4.3.8** (16 December). **4.3.9** (the review fixes from the night of 17 to 18 December, invisible test
windows, "No data" in charts, the taskbar bar staying put) is pushed; the owner still has to publish release v4.3.9. Check `git status` and
`api.github.com/repos/.../releases` before saying what is pending. Git pushes from a Claude session work: the owner
signed in to Git Credential Manager once.

## Layout

```
src/App/          TrayApp (lifetime, tray, menus, notifications), Updater, DeviceReport, diagnostics
src/Core/         Store (devices, glitch and charge filters), Settings, History, Poller, SafeFile, Json, Log
src/Providers/    LogitechGHub (websocket 127.0.0.1:9010), RazerSynapse (log files), DualSense (HID),
                  WindowsBluetooth (battery property on any device node, grouped by container),
                  Xbox (XInput), HidBattery (standard HID battery usages), HeadsetControl (external exe)
src/UI/           Dashboard (settings window), Flyout, Toast, LanguagePicker, ColorPicker, Theme, Controls/*
src/Rendering/    taskbar bar, tray icons, IconLib, IconSet.g.cs (generated by gen_icons.py)
src/Taskbar/      the bar embedded in the taskbar
src/Interop/      Win32 declarations (Native.cs)
src/Localization/ L.g.cs, generated by gen_l.py from i18n_table.txt (lint checks it is up to date)
tools/            i18n_table.txt, gen_l.py, icons.txt, gen_icons.py, lint.py, dev-watch.ps1
```

## Seeing the UI and diagnosing on the owner's PC

Arctery reads request files in `%APPDATA%\Arctery` and answers there:
- `snapshot.request` → `shots\*.png` (every page, flyout, toasts, tray icons, charts, several languages)
- `selftest.request` → `selftest.txt`
- `razer.request` → `razer-diag.txt`
- `quit.request` → Arctery exits cleanly
- Settings → About → "Create report" → `arctery-device-report.txt` (HID devices with their report fields and
  vendor feature bytes, Bluetooth nodes with battery properties, XInput). Bluetooth addresses and serials are masked.

Snapshot and self-test windows never show: `TrayApp.Offscreen(form)` puts them at -32000,-32000 with opacity 0 and an
owner (not in Alt+Tab or the taskbar), `TrayApp.Shooting` makes them open without taking the focus, and
`CloseShotWindows` closes whatever is left even after an error. The self-test finds the element under a click itself
(`HitTest`) and raises Click, because WinForms only raises it for a window under the real mouse. Any new test window
must go through `Offscreen`.

Log: `%APPDATA%\Arctery\log.txt` (start lines carry the version). `dev-watch.cmd` starts a hidden helper that runs
`install.cmd quiet` whenever `deploy.request` appears in the project folder.

## Known facts from the owner's devices

- Logitech G HUB can report 100 % for a second after the cable is pulled and then count down 1 % a second; Store
  holds a jump of more than 1 % until it has lasted 15 s, and History drops such bursts.
- Synapse 4 lists some headsets twice, once with serial `NOSERIALNUMBER`; `RazerProvider.Sn()` treats placeholders as
  no serial and the copy is skipped.
- Bluetooth earbuds often keep the battery on the "Hands-Free AG" profile node, not on the device node.
- G HUB mice and keyboards sleep (NOT_CONNECTED) many times a day. The time-left estimate (`History.Measure`) is
  percent per hour of connected time over the last week; sleep and app-off time do not count. Shown in hours, never
  days (it is time of use, not calendar time). The old short-session method gave 2 to 3 times too little time left.
- Synapse `products_<pid>_ui*.log` holds 2 MB React state dumps ("eq dom") with a stale `"level":100`; only
  `background-manager*` and `products_<pid>_mw*` are real events. `"chargingStatus":"off"` comes with a placeholder
  level 100. `History.DropSpikes` removes single upward spikes without charging from old history on load.
- G HUB, Synapse and Bluetooth keep listing devices that are off. A device removed by the user goes into
  `Settings.Forgotten` and `Store` ignores it until it reports Connected; then it is back as a new device.
  Removal is only possible while the device is not connected, after a confirmation (`UI/ConfirmDialog.cs`).

## Backup and restore

- General → Files: "Save a backup" writes one zip (`arctery-backup.json` marker, `settings.json`, `history.json`,
  `icons/*` for pictures chosen as device icons, paths stored relative). `src/App/Backup.cs`.
- Restore checks the zip, asks (`ConfirmDialog`), copies it to `%APPDATA%\Arctery\restore.zip` and starts a new copy
  with `--restore --wait <pid>`; the new copy applies it in `Program.Main` before anything loads (the old copy would
  otherwise save its own history over it on exit). Razer `Imported` offsets are cleared, so Synapse logs are read again.
- Device keys from G HUB, Razer, DualSense and USB carry over to another PC; Bluetooth keys contain the PC's radio
  instance, so Bluetooth devices may come back as new ones there.

## Running things from a Claude session

- The session sets `NoDefaultCurrentDirectoryInExePath=1`, so `cmd /c build.cmd` from the project folder fails with
  "not recognized". Give `build.cmd` its full path; `install.cmd` calls it by its full path itself.
- **Never leave Arctery running as a child of the Claude session.** Everything started from it lives in the Claude
  app's job object, and when the app updates or restarts it closes the whole job: Arctery vanishes silently (no
  "Stopped" line, no crash event; it happened on 4 and 16 December). After `install.cmd quiet`, write `quit.request`,
  wait for the exit, and start it detached through WMI:
  `Invoke-CimMethod Win32_Process -MethodName Create -Arguments @{CommandLine='"%LOCALAPPDATA%\Programs\Arctery\Arctery.exe" --autostart'}`
  (expand the path). The log ends every normal exit with "Stopped"; without it the process was ended from outside.
- Write commit message files without a BOM (`[IO.File]::WriteAllText`); PowerShell 5 `Set-Content -Encoding utf8`
  adds one and it ends up in the subject line.
- Snapshots also include `confirm*.png` (the remove question in several languages), `restore*.png` (the restore
  question), `forget-*.png`, `general-end.png` (the bottom of General with the backup rows), `<lang>-devices.png` and
  `<lang>-devices-display.png` (the editor's display rows) and `chart-*-shot_empty.png` (a chart with no data).
- A day or period without battery data shows a grey "No data" (`chart.nodata`), never a dash or 0 %: the owner
  rejected both.

## Open items

- **HeadsetControl:** the owner dislikes that a row asks people to download someone else's program. Options offered:
  remove it, keep it silent, download it automatically, or write our own support for popular headsets (needs testers
  with those headsets). No decision yet; ask before changing.
- **General page is crowded:** proposal to move all data sources behind one "Data sources" row with its own screen,
  and merge the two PlayStation rows. Not approved yet.
- **A4tech G9-500FS (receiver 09da:2403):** no standard battery field; vendor feature report #3 (42 bytes) may carry
  it. Needs two device reports from the same mouse, fresh and weak batteries, to compare.
- **Microsoft Defender** flagged a release zip as a virus on one PC (false positive). Owner should submit it at
  microsoft.com/wdsi/filesubmission as a software developer. Code signing (for example SignPath for open source) would
  help for good.
