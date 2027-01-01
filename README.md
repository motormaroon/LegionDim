# <img src="LegionDim-preview.png" width="48" height="48" alt=""> LegionDim

[![Build](https://github.com/motormaroon/LegionDim/actions/workflows/build.yml/badge.svg)](https://github.com/motormaroon/LegionDim/actions/workflows/build.yml)

A small Windows tray app for the Spectrum keyboard backlight on the Lenovo Legion Pro 7 16IAX10H (83F5). It gives Fn+Up/Down more useful brightness steps and adds "Extra Dim" modes that go below the firmware's lowest setting.

| Dark theme | Light theme |
|---|---|
| ![LegionDim icon at app and tray sizes on a dark background](docs/icon-dark.png) | ![LegionDim icon at app and tray sizes on a light background](docs/icon-light.png) |
| ![Tray menu with the Brightness submenu open, Dark theme](docs/menu-dark.png) | ![Tray menu with the Brightness submenu open, Light theme](docs/menu-light.png) |
| ![Keyboard color theme menu, Dark theme](docs/colors-dark.png) | ![Keyboard color theme menu, Light theme](docs/colors-light.png) |
| ![Brightness flyout with a slider and a 10% button, Dark theme](docs/flyout-dark.png) | ![Brightness flyout, Light theme](docs/flyout-light.png) |
| ![On-screen indicator showing 70%, Dark theme](docs/indicator-dark.png) | ![On-screen indicator, Light theme](docs/indicator-light.png) |

The first row shows the icon at 128, 64, 32, 24, 20 and 16 px. Windows uses 16–32 px in the tray, depending on display scaling. The remaining rows show the Brightness and Keyboard color theme tray menus, the flyout that a left-click opens, and the on-screen indicator. The menu follows Windows' light or dark mode unless you pick one under **App theme** in Settings.

## Features

- **Better Fn steps:** Fn+Up/Down use 10% steps by default. Settings also offers Classic and native levels.
- **Brightness menu and flyout:** Off through 100% in 10% steps. Lenovo presets skip 10%. Right-click the tray icon for the menu, or left-click it for a slider that the mouse wheel moves.
- **Keyboard color themes:** Lenovo presets, White, Pink & White, and Orange & Blue.
- **Startup lighting:** Orange & Blue at 10% on first run. LegionDim restores the last brightness and theme you chose on later runs.
- **Hotkey:** Ctrl+Alt+D toggles 10% with the current static theme (you can change the shortcut).
- **Evening schedule:** optionally switch to a keyboard theme and brightness between two times each day.
- **Idle off:** optionally turn the backlight off after some minutes without input, and back on at the next key or mouse movement.
- **On-screen indicator** when the level changes from the Fn keys, hotkey or schedule. It makes no sound and leaves nothing in the notification centre.
- **Start with Windows:** optional; no admin rights needed.
- **Dark, light or system menu:** follows Windows' light/dark mode by default, and high-contrast mode when it's on.
- **Update check on request:** **Help ▸ Check for updates** in the tray menu. An installed copy can download and install the new version for you.
- **Lightweight:** no service, driver or keyboard hook, and no network access unless you choose **Check for updates**. The hotkey uses Windows' `RegisterHotKey`, which claims that one combination and sees no other keys. It doesn't need Legion Space or Legion Toolkit.

## Install

There are two ways to get LegionDim. Both are the same app.

| | Installer | Portable zip |
|---|---|---|
| File | `LegionDim-Setup-<version>.exe` | `LegionDim-<version>-portable.zip` |
| Location | `%LOCALAPPDATA%\Programs\LegionDim` | Any folder you choose |
| Settings | Windows registry | `LegionDim.ini` in the app's folder |
| Start menu entry and uninstaller | Yes | No |

Only one copy of LegionDim runs at a time, even if you have both, and even across Windows accounts signed in at once. Starting another copy while one is running does nothing.

### Installer

Run `LegionDim-Setup-<version>.exe` from the [latest release](https://github.com/motormaroon/LegionDim/releases/latest).

- It installs for your Windows account only, to `%LOCALAPPDATA%\Programs\LegionDim`, with no admin prompt.
- It adds Start menu entries and an optional desktop shortcut. You can choose to start LegionDim when you sign in.
- If LegionDim is already running, setup closes it first and starts the new version afterwards, which brings your lighting back.
- Uninstall from **Settings › Apps › Installed apps**. Log files are kept.

The installer is unsigned, so Windows may say the publisher is unknown.

### Portable zip

1. Extract `LegionDim-<version>-portable.zip` from the [latest release](https://github.com/motormaroon/LegionDim/releases/latest) anywhere you can write to, such as `D:\Apps`. It creates a `LegionDim` folder.
2. Run `LegionDim.exe` from that folder.

The folder's `LegionDim.ini` is what makes this copy portable. While that file is next to `LegionDim.exe`, all settings are saved there instead of the registry, and the log stays in the same folder.

**Start with Windows** is the one exception: Windows only reads startup apps from the registry, so it adds an entry there pointing to this folder. Turn it off before you move or delete the folder.

To remove the portable copy, exit it from its tray menu and delete the folder.

## Usage

LegionDim runs in the notification area. You may need to open the hidden-icons arrow to find it. Starting it a second time does nothing.

### Fn keys

Choose **Fn brightness steps** in Settings. Fn+Up moves right and Fn+Down moves left.

| Setting | Brightness sequence |
|---|---|
| Classic | Off ↔ 20% ↔ 70% ↔ 100% |
| Fine (native levels) | Off ↔ 20% ↔ 30% ↔ … ↔ 100% |
| 10% steps (default) | Off ↔ 10% ↔ 20% ↔ 30% ↔ … ↔ 100% |

Choose **Keyboard color theme** from the tray menu to set the key colors independently. Static themes support a synthetic 10% level. Lenovo presets skip from Off to 20% because the keyboard has no native 10% level.
If you've picked another level from the menu, the next Fn press moves to the nearest step in that direction.

### Flyout

Left-click the tray icon for a small window with a brightness slider. Drag it, use the arrow keys, or scroll the mouse wheel over it. For static themes, its button switches to 10% or restores the previous brightness. Click anywhere else, or press Esc, to close it.

(Windows doesn't send mouse-wheel events to tray icons themselves, so scrolling works in the flyout rather than directly on the icon.)

### Tray menu

| Item | What it does |
|---|---|
| **Brightness ▸** | Off through 100% in 10% steps. Lenovo presets skip 10%. The title shows the current level. Greyed out while the keyboard is disconnected. |
| **Keyboard color theme ▸** | Lenovo presets, White, Pink & White, and Orange & Blue. Choose Lenovo presets to cycle the built-in lighting with Fn+Space. Orange & Blue uses the captured Lenovo preset's static key colors and supports 10%. |
| **Settings…** | Opens the Settings window, which holds every option. See below. |
| **Help ▸ Check for updates** | Looks for a newer version on GitHub. See below. |
| **Help ▸ Open log** | Opens `LegionDim.log` in Notepad. |
| **Help ▸ About LegionDim** | Shows the version, whether this copy is installed or portable, the license and a link to this repository. |
| **Exit** | Quits LegionDim. Brightness stays where it is, and Fn keys go back to the firmware's steps. |

### Extra Dim modes

These set the keyboard to its lowest native brightness and replace colors and effects with static dim lighting. Your saved lighting profiles aren't changed.

| Mode | Ordinary keys and chassis | Highlights |
|---|---|---|
| Extra Dim (White) | white `64/64/64` | none |
| Pink & White (Standard) | white `64/64/64` | pink `96/24/60`: F1, Tab, W, A, S, D, Fn, Backspace, Enter, PrtSc<br>yellow `96/84/0`: Delete |
| Pink & White (Dimmer) | white `48/48/48` | same as Pink & White (Standard) |
| Pink & White (Dimmest) | white `32/32/32` | same as Pink & White (Standard) |
| Orange & Blue | blue | orange on F1, Tab, W, A, S, D, Fn, Backspace, Enter and PrtSc, and yellow on Delete |

Values are RGB commands, not measured light output. The Dimmer and Dimmest background settings reduce the glow around ordinary keys, which also makes their legends dimmer. They replace the separate Low Spill and Lower Spill themes.

To leave Extra Dim, do one of these:

- Pick any normal brightness from the menu.
- Press Fn+Up (to 20%) or Fn+Down (to Off).
- Press Fn+Space to return to the keyboard's own effects.
- Exit LegionDim, which restores the previous lighting.

If LegionDim is interrupted while Extra Dim is on, it restores normal lighting the next time it starts. Extra Dim only comes back on by itself if you had chosen it last and **Restore … when LegionDim starts** is on, or the evening schedule is on.

### Settings window

![LegionDim settings window](docs/settings.png)

| Option | What it does |
|---|---|
| **Start with Windows** | Starts LegionDim when you sign in. |
| **App theme** | Dark, Light, or System (the default), which follows Windows' light/dark mode. Applies to the menu, flyout, indicator and windows. |
| **Restore lighting at startup** | On by default. Starts at 10% with Orange & Blue until you choose your own lighting. On later starts, LegionDim restores your saved choice. Levels set by the schedule or idle off aren't remembered as your choice. |
| **Show the level on screen** | On by default. Shows the indicator for about 1.5 s when the Fn keys, the hotkey or the schedule change the level. Changes from the menu or flyout don't show it. |
| **Pink & White background** | Standard, Dimmer, or Dimmest. Changes the ordinary white keys while keeping the pink and yellow accents. |
| **Hotkey** | On by default, Ctrl+Alt+D. Click the box and press a new combination; it needs Ctrl or Alt. If another program already uses it, LegionDim tells you and leaves it unregistered. |
| **Every day, switch to** | Off by default. Switches to the chosen keyboard theme and brightness at the start time, and restores your previous lighting at the end time, unless you changed it yourself in between. If LegionDim starts inside the time window, it switches straight away. |
| **Turn the backlight off after N minutes** | Off by default. Uses Windows' last-input time, so it counts any keyboard or mouse input. The next input restores the level or Extra Dim mode from before. |

After the laptop wakes from sleep, LegionDim waits a few seconds and puts back the level or Extra Dim mode that was on. It does the same if the keyboard disconnects and reconnects.

### Updates

LegionDim never checks for updates on its own. Choose **Help ▸ Check for updates** from the tray menu, and it asks GitHub for the latest release of this repository. Nothing else is sent, apart from the app's name in the request.

- **If you're up to date,** it says so.
- **New version available:** it shows what's new, taken from the release notes.
- **Installed copy:** it asks before downloading. It then downloads the new installer, checks it against the release's `SHA256SUMS.txt` and runs setup. Setup closes LegionDim and starts the new version, which restores your lighting.
- **Portable copy:** it offers to open the release page, where you can download the new zip. Exit LegionDim, then copy the new `LegionDim.exe` over the old one. Keep your own `LegionDim.ini`: the one in the zip has default settings.

### Command line

```powershell
.\LegionDim.exe --exit                   # Close the running copy, same as the menu's Exit
.\LegionDim.exe --extra-dim              # Start in Extra Dim (White)
.\LegionDim.exe --extra-dim-color        # Start in Extra Dim (Color)
.\LegionDim.exe --extra-dim-low-spill    # Start in Color, Low Spill
.\LegionDim.exe --extra-dim-lower-spill  # Start in Color, Lower Spill
```

`--exit` waits up to 15 seconds. It returns 0 if no copy is left running, or 1 if one still is.

### Settings

| Setting | Stored in |
|---|---|
| Autostart | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `LegionDim`. If you move the EXE, turn **Start with Windows** off and on again. |
| Theme | Installed: `HKCU\Software\LegionDim`, value `Theme` (0 = Dark, 1 = Light, 2 = System).<br>Portable: `LegionDim.ini`, `Theme=Dark`, `Light` or `System`. |
| Everything else | Installed: text values under `HKCU\Software\LegionDim`.<br>Portable: lines in `LegionDim.ini`. The names include `KeyboardColorTheme`, `FnSteps`, `RestoreAtStartup`, `ShowIndicator`, `HotkeyEnabled`, `Hotkey`, `ScheduleEnabled`, `ScheduleStart`, `ScheduleEnd`, `ScheduleMode`, `IdleEnabled`, `IdleMinutes`, plus `LastLevel`, `LastMode` and `LastExtraDim`, which LegionDim keeps up to date itself. |

## Limitations

- **Brief flash:** the firmware handles each Fn press first and LegionDim then corrects it, so you may see a short flash at the old level.
- **Other lighting apps:** Legion Space may override LegionDim; close it if so. LegionDim can't tell an upward brightness change made by another app from Fn+Up.
- **Chassis lights:** the keyboard's global brightness also controls the chassis lights; they can't be set separately.
- **Key glow:** each key has a single lamp, so the glow around a keycap can't be dimmed without dimming its legend.
- **Percentages** are Lenovo's labels, not measured brightness.
- **Sleep and resume:** re-applying the lighting after a real sleep is tested by simulating the resume event; how the firmware behaves across every kind of sleep (modern standby, hibernate) hasn't been checked on hardware.

## How it works

LegionDim talks to the keyboard controller (`048D:C197`) through two vendor HID collections only:

- `FF89:0007`: brightness feature report 7 (read `0xCD`, write `0xCE`).
- `FF99:0010`: brightness input report 5, used to detect Fn presses.

The Classic steps map to hardware levels `0, 1, 6, 9`. Extra Dim also uses the lighting-owner command (`0xAA`) and the standard HID LampArray on `048D:C193` (`0059:0001`, 318 lamps on this unit). Key positions come from the LampArray's own attributes. Normal lighting is restored by returning the array to autonomous mode.

It never reads the typing collection. Connections and errors are logged to `LegionDim.log`, which is capped at about 128 KiB.

Protocol references:

- [Exact-model Linux driver submission](https://lkml.indiana.edu/hypermail/linux/kernel/2611.3/09846.html)
- [Lenovo Legion Toolkit brightness controller](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit/blob/master/LenovoLegionToolkit.Lib/Controllers/SpectrumKeyboardBacklightController.cs)
- [Exact-model LampArray protocol submission](https://lkml.rescloud.iu.edu/hypermail/linux/kernel/2611.1/05049.html)

## Building

Exit LegionDim first, then run the build scripts:

```powershell
.\build.ps1             # Builds LegionDim.exe with the .NET Framework compiler that ships with Windows
.\build-installer.ps1   # Builds the installer into dist\ (needs Inno Setup 6, or -Compiler <path to ISCC.exe>)
.\build-portable.ps1    # Builds the portable zip into dist\
.\build-release.ps1     # Builds the EXE, installer, zip and SHA256SUMS.txt; -Publish also creates the GitHub release
```

Installer tests:

- `installer\test-installer.ps1` checks install, upgrade, startup choices and removal in a test folder.
- `installer\test-installer-close.ps1` checks upgrading and uninstalling over a running copy. It closes and restarts your running LegionDim.

### Releasing

1. Set the new version in `LegionDim.Version` near the top of `src\Program.cs`. The installer and zip names follow it. Add a `## <version>` section to [CHANGELOG.md](CHANGELOG.md): it becomes the release notes, and **Check for updates** shows it. Commit and push.
2. Tag that commit and push the tag:

   ```powershell
   git tag v1.0.1
   git push origin v1.0.1
   ```

   GitHub Actions builds everything on a clean Windows machine and creates the release `v<version>` with the installer, the zip and `SHA256SUMS.txt`. It refuses if the tag doesn't match `LegionDim.Version`.

You can also publish from your own PC with `.\build-release.ps1 -Publish`.

### Continuous integration

[`.github/workflows/build.yml`](.github/workflows/build.yml) runs on every push to `main` and every pull request. It builds the EXE, runs `--self-test` (the Fn step mapping, schedule times, hotkey parsing, release-notes trimming and `LegionDim.ini` handling; see `src\SelfTest.cs`), and builds the installer, zip and checksums. Each run's files are kept as a download on its Actions page for 7 days. Checks that need the Legion keyboard (`--hardware-check` and the Extra Dim checks) can't run there and stay manual.

**Check for updates** reads the latest release without signing in, so it only works while this repository is public. Publish all three files: an installed copy won't install a release without a matching checksum.

### Diagnostics

These write their results next to the EXE:

```powershell
.\LegionDim.exe --status          # Device collections and current brightness -> status.txt
.\LegionDim.exe --self-test       # Logic checks, no hardware needed -> self-test.txt
.\LegionDim.exe --hardware-check  # Writes the current level back and checks the echo (don't run while the tray app is running)
.\LegionDim.exe --lighting-status # LampArray attributes -> lighting-status.txt
.\LegionDim.exe --lamp-map        # Per-lamp key bindings -> lamp-map.csv
```

The source is in `src\`, one file per part (`Tray.cs` for the tray app, `Spectrum.cs`, `LampArray.cs` and `Hid.cs` for the keyboard, `Updater.cs`, `Settings.cs` and the dialogs). `tools\` holds the integration checks used during development (`BrightnessCheck.cs`, `ExtraDimCheck.cs`, `ColorMapCheck.cs`), compiled together with `src\*.cs`. They write their results next to their own EXE. `make_icon.py` regenerates the icon artwork and needs Pillow.

`tools\Screenshots.cs` renders the tray menu and Settings screenshots in `docs\` offscreen, with no keyboard needed and nothing shown on screen. It builds its own copy of the menu, so update it when the menu in `Tray.cs` changes:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /out:tools\Screenshots.exe /main:Screenshots "/resource:LegionDim.ico,LegionDim.ico" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll src\*.cs tools\Screenshots.cs
.\tools\Screenshots.exe docs
```

## License

[MIT](LICENSE). LegionDim is an independent tool and isn't affiliated with Lenovo.
