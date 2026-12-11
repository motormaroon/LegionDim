# LegionDim

[![Build](https://github.com/motormaroon/LegionDim/actions/workflows/build.yml/badge.svg)](https://github.com/motormaroon/LegionDim/actions/workflows/build.yml)

A small Windows tray app for the Spectrum keyboard backlight on the Lenovo Legion Pro 7 16IAX10H (83F5). It gives Fn+Up/Down more useful brightness steps and adds "Extra Dim" modes that go below the firmware's lowest setting.

| Dark theme | Light theme |
|---|---|
| ![LegionDim icon at app and tray sizes on a dark background](docs/icon-dark.png) | ![LegionDim icon at app and tray sizes on a light background](docs/icon-light.png) |
| ![Tray menu with the Brightness submenu open, Dark theme](docs/menu-dark.png) | ![Tray menu with the Brightness submenu open, Light theme](docs/menu-light.png) |

The icon is shown at 128, 64, 32, 24 and 16 px; Windows uses 16–32 px in the tray, depending on display scaling. Switch the menu between Dark and Light from its **Theme** submenu.

## Features

- **Better Fn steps:** Fn+Up/Down cycle through `Off ↔ 20% ↔ 70% ↔ 100%`.
- **Brightness menu:** Off, or 20% to 100% in 10% steps, from the tray icon.
- **Extra Dim modes:** dim white, or dim white with colored highlight keys.
- **Start with Windows:** optional; no admin rights needed.
- **Dark or light menu:** follows Windows high-contrast mode when it's on.
- **Update check on request:** **Check for updates** in the tray menu. An installed copy can download and install the new version for you.
- **Lightweight:** no service, driver or keyboard hook, and no network access unless you choose **Check for updates**. It doesn't need Legion Space or Legion Toolkit.

## Install

There are two ways to get LegionDim. Both are the same app.

| | Installer | Portable zip |
|---|---|---|
| File | `LegionDim-Setup-1.0.0.exe` | `LegionDim-1.0.0-portable.zip` |
| Location | `%LOCALAPPDATA%\Programs\LegionDim` | Any folder you choose |
| Settings | Windows registry | `LegionDim.ini` in the app's folder |
| Start menu entry and uninstaller | Yes | No |

Only one copy of LegionDim runs at a time, even if you have both, and even across Windows accounts signed in at once. Starting another copy while one is running does nothing.

### Installer

Run `LegionDim-Setup-1.0.0.exe`.

- It installs for your Windows account only, to `%LOCALAPPDATA%\Programs\LegionDim`, with no admin prompt.
- It adds Start menu entries and an optional desktop shortcut. You can choose to start LegionDim when you sign in.
- If LegionDim is already running, setup closes it first. If an Extra Dim mode was on, select it again afterwards.
- Uninstall from **Settings › Apps › Installed apps**. Log files are kept.

The installer is unsigned, so Windows may say the publisher is unknown.

### Portable zip

1. Extract `LegionDim-1.0.0-portable.zip` anywhere you can write to, such as `D:\Apps`. It creates a `LegionDim` folder.
2. Run `LegionDim.exe` from that folder.

The folder's `LegionDim.ini` is what makes this copy portable. While that file is next to `LegionDim.exe`, the theme is saved there (`Theme=Dark` or `Theme=Light`) instead of the registry, and the log stays in the same folder.

**Start with Windows** is the one exception: Windows only reads startup apps from the registry, so it adds an entry there pointing to this folder. Turn it off before you move or delete the folder.

To remove the portable copy, exit it from its tray menu and delete the folder.

## Usage

LegionDim runs in the notification area. You may need to open the hidden-icons arrow to find it. Starting it a second time does nothing.

### Fn keys

While LegionDim is running, Fn+Up and Fn+Down step through:

```
Off <-> 20% <-> 70% <-> 100%
```

If you've picked another level from the menu, the next Fn press moves to the nearest step in that direction.

### Tray menu

| Item | What it does |
|---|---|
| **Brightness** | Sets Off or 20–100%. Greyed out while the keyboard is disconnected. |
| **Extra Dim** modes | See below. |
| **Start with Windows** | Toggles autostart at sign-in. |
| **Check for updates** | Looks for a newer version on GitHub. See below. |
| **About LegionDim** | Shows the version, whether this copy is installed or portable, the license and a link to this repository. |
| **Theme** | Dark (default) or Light menu. |
| **Exit** | Quits LegionDim. Brightness stays where it is, and Fn keys go back to the firmware's steps. |

### Extra Dim modes

These set the keyboard to its lowest native brightness and replace colors and effects with static dim lighting. Your saved lighting profiles aren't changed.

| Mode | Ordinary keys and chassis | Highlights |
|---|---|---|
| Extra Dim (White) | white `64/64/64` | none |
| Extra Dim (Color) | white `64/64/64` | pink `96/24/60`: F1, Tab, W, A, S, D, Fn, Backspace, Enter, PrtSc<br>yellow `96/84/0`: Delete |
| Color, Low Spill | white `48/48/48` | same as Color |
| Color, Lower Spill | white `32/32/32` | same as Color |

Values are RGB commands, not measured light output. The Low Spill modes reduce the glow around ordinary keys, which also makes their legends dimmer.

To leave Extra Dim, do one of these:

- Pick any normal brightness from the menu.
- Press Fn+Up (to 20%) or Fn+Down (to Off).
- Press Fn+Space to return to the keyboard's own effects.
- Exit LegionDim, which restores the previous lighting.

If LegionDim is interrupted while Extra Dim is on, it restores normal lighting the next time it starts. Extra Dim is never turned on automatically at sign-in.

### Updates

LegionDim never checks for updates on its own. Choose **Check for updates** from the tray menu, and it asks GitHub for the latest release of this repository. Nothing else is sent, apart from the app's name in the request.

- **If you're up to date,** it says so.
- **Installed copy:** it asks before downloading. It then downloads the new installer, checks it against the release's `SHA256SUMS.txt` and runs setup. Setup closes LegionDim and starts the new version. If an Extra Dim mode was on, select it again afterwards.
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
| Theme | Installed: `HKCU\Software\LegionDim`, value `Theme` (0 = Dark, 1 = Light).<br>Portable: `LegionDim.ini`, `Theme=Dark` or `Theme=Light`. |

## Limitations

- **Brief flash:** the firmware handles each Fn press first and LegionDim then corrects it, so you may see a short flash at the old level.
- **Other lighting apps:** Legion Space may override LegionDim; close it if so. LegionDim can't tell an upward brightness change made by another app from Fn+Up.
- **Chassis lights:** the keyboard's global brightness also controls the chassis lights; they can't be set separately.
- **Key glow:** each key has a single lamp, so the glow around a keycap can't be dimmed without dimming its legend.
- **Percentages** are Lenovo's labels, not measured brightness.
- **Sleep and resume** haven't been tested.

## How it works

LegionDim talks to the keyboard controller (`048D:C197`) through two vendor HID collections only:

- `FF89:0007`: brightness feature report 7 (read `0xCD`, write `0xCE`).
- `FF99:0010`: brightness input report 5, used to detect Fn presses.

The custom steps map to hardware levels `0, 1, 6, 9`. Extra Dim also uses the lighting-owner command (`0xAA`) and the standard HID LampArray on `048D:C193` (`0059:0001`, 318 lamps on this unit). Key positions come from the LampArray's own attributes. Normal lighting is restored by returning the array to autonomous mode.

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

1. Set the new version in `LegionDim.Version` near the top of `LegionDim.cs`. The installer and zip names follow it. Commit and push.
2. Tag that commit and push the tag:

   ```powershell
   git tag v1.0.1
   git push origin v1.0.1
   ```

   GitHub Actions builds everything on a clean Windows machine and creates the release `v<version>` with the installer, the zip and `SHA256SUMS.txt`. It refuses if the tag doesn't match `LegionDim.Version`.

You can also publish from your own PC with `.\build-release.ps1 -Publish`.

### Continuous integration

[`.github/workflows/build.yml`](.github/workflows/build.yml) runs on every push to `main` and every pull request. It builds the EXE, runs `--self-test`, and builds the installer, zip and checksums. Each run's files are kept as a download on its Actions page for 7 days. Checks that need the Legion keyboard (`--hardware-check` and the Extra Dim checks) can't run there and stay manual.

**Check for updates** reads the latest release without signing in, so it only works while this repository is public. Publish all three files: an installed copy won't install a release without a matching checksum.

### Diagnostics

These write their results next to the EXE:

```powershell
.\LegionDim.exe --status          # Device collections and current brightness -> status.txt
.\LegionDim.exe --self-test       # Mapping checks, no hardware needed -> self-test.txt
.\LegionDim.exe --hardware-check  # Writes the current level back and checks the echo (don't run while the tray app is running)
.\LegionDim.exe --lighting-status # LampArray attributes -> lighting-status.txt
.\LegionDim.exe --lamp-map        # Per-lamp key bindings -> lamp-map.csv
```

`BrightnessCheck.cs`, `ExtraDimCheck.cs` and `ColorMapCheck.cs` are the integration checks used during development. `make_icon.py` regenerates the icon artwork and needs Pillow.

## License

[MIT](LICENSE). LegionDim is an independent tool and isn't affiliated with Lenovo.
