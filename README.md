# LegionDim

A small Windows tray helper for the built-in Spectrum keyboard on this Lenovo Legion Pro 7 16IAX10H (83F5).

## Install or update

Run `LegionDim-Setup-1.0.0.exe`. If LegionDim is running, setup and uninstall close it first with `LegionDim.exe --exit`, exactly as its tray menu's **Exit** would. That also restores normal lighting if an extra-dim mode was on, so choose it again afterwards. A silent update (`/VERYSILENT`) starts the new copy again; an interactive one offers **Launch LegionDim** on its last page. A copy too old to understand `--exit` keeps running, and setup then refuses: exit it from its tray menu and run setup again.

The installer targets your Windows account and defaults to `%LOCALAPPDATA%\Programs\LegionDim`. It does not request administrator rights. It adds Start menu launch and uninstall entries, with an optional desktop shortcut. **Start LegionDim when I sign in to Windows** is selected when an existing LegionDim autostart entry is present; you can change that choice. On installation, enabled autostart is updated to the new executable path. Existing portable files under `D:\Apps\KBBackLight` are not removed.

Uninstall through Windows Settings > Apps > Installed apps, or the Start menu uninstall shortcut. Uninstall removes its application files, shortcuts, registration and its own autostart entry. Generated logs are retained, and an autostart entry pointing to a different copy is preserved. The package is unsigned, so Windows may identify its publisher as unknown.

Installer source is `installer\LegionDim.iss`. Run `build-installer.ps1` with Inno Setup 6 installed, or provide `-Compiler` with the path to `ISCC.exe`. The installer is written to `dist`. `installer\test-installer.ps1` builds a separate validation package and checks installation, upgrade, startup choices and removal in a workspace test folder, restoring the original startup registry value afterward. These checks do not launch the test application's keyboard controller. `installer\test-installer-close.ps1` checks the closing: upgrading and uninstalling over a running copy, and refusing when a copy will not exit. It does run the application, so it first closes any running LegionDim with `--exit` and starts it again afterwards, without restoring an extra-dim mode.

While it runs, Fn+Up and Fn+Down follow these steps:

```
Off <-> 20% <-> 70% <-> 100%
```

The keyboard firmware still processes each shortcut first. LegionDim reads the controller's brightness event and immediately corrects its result. A brief flash at the original brightness is possible. The percentages follow Legion Space's labels, not measured light output.

## Use

Double-click `LegionDim.exe`. It runs in the notification area, possibly under Windows' hidden icons arrow. A second launch exits immediately if one instance is already running.

The colorful keyboard and half-lit amber sun icon is embedded in the EXE and used in the tray. Blue, mint, purple and pink keys sit on a violet background. The ICO includes sizes from 16 to 256 pixels, with simplified artwork at tray sizes. `LegionDim.png` is the large preview; `make_icon.py` regenerates the original artwork using Pillow. Pillow is not needed to build or run the helper.

Right-click the tray icon and open **Brightness** to choose **Off**, or **20%, 30%, 40%, 50%, 60%, 70%, 80%, 90%, 100%**. The current selection has a check mark, and the submenu title shows the current level. This changes the keyboard and chassis lights immediately. The control is unavailable while the keyboard is disconnected, and becomes available when it reconnects.

**Extra Dim (White)** selects static dim white (`RGB 64/64/64`) through the laptop's standard HID LampArray and sets the native brightness to its lowest nonzero level. This is intended to be dimmer than ordinary white at the setting labelled 20%; it is not a measured percentage. The initial `128/128/128` trial was reduced by another half after the user requested further dimming. It temporarily replaces colors and animated effects on the keyboard and chassis. Existing stored lighting profiles are not rewritten.

**Extra Dim (Color)** keeps that same dim-white base and adds the highlights from the user's keyboard photo: **F1, Tab, W, A, S, D, Fn, Backspace, Enter, PrtSc** are pink (`96/24/60`); **Delete** is yellow (`96/84/0`). The highlight color values were increased by 50% at the user's request for more contrast. The other keys and chassis lights remain at dim white `64/64/64`. Key locations are obtained from the keyboard's own LampArray attributes, including this model's Fn binding `00FE`, rather than guessed from lamp indexes. Switching back to plain extra dim restores uniform dim white.

The light beneath a keycap's edges cannot be adjusted independently of its legend through this interface. For example, G has one controllable lamp, ID 60. Lowering that lamp's intensity dims both the letter and the visible spill. The photo's edge glow appears consistent with the physical keycap gap; software does not expose a way to mask only that glow.

**Extra Dim (Color, Low Spill)** is a separate comparison option. Ordinary keys and chassis lights use white `48/48/48`, 25% lower color values than the original colored mode's `64/64/64`. The same eleven highlights retain pink `96/24/60` and yellow `96/84/0`. This is intended to reduce ordinary-key spill and increase highlight contrast; it also makes ordinary key legends dimmer. The original plain and colored extra-dim options are unchanged.

**Extra Dim (Color, Lower Spill)** adds a further comparison step. Ordinary keys and chassis lights use white `32/32/32`: one-third lower color values than Low Spill and half the original colored mode's white values. Pink and yellow highlights remain `96/24/60` and `96/84/0`. The earlier options remain available. These ratios describe RGB commands, not measured optical brightness or spill.

Choose any normal brightness level to restore the controller's usual lighting. While any extra-dim mode is active, Fn+Up returns to normal 20% and Fn+Down turns the lights off. Fn+Space also returns control to the controller's effects when its event is received. Exiting normally restores the lighting and brightness used before extra dim. If the app is interrupted, `extra-dim-recovery.txt` lets the next launch restore normal lighting; extra dim is not automatically re-enabled at sign-in. The one-time `--extra-dim`, `--extra-dim-color`, `--extra-dim-low-spill`, and `--extra-dim-lower-spill` launch arguments activate the corresponding mode after connecting.

Use Fn+Down to reach Off, then Fn+Up three times to check the new sequence. The reverse sequence should work with Fn+Down.

The Fn keys continue to use Off, 20%, 70%, 100% even after you choose an intermediate level from the menu. The next press moves to the next custom step in its direction. The helper tracks its own brightness writes so their notifications are not mistaken for additional Fn presses.

Right-click the tray icon and choose **Exit (restore normal Fn steps)** to stop the helper. Exiting leaves the current brightness in place; subsequent shortcuts use their original firmware behavior.

To quit from a command line or script, run `LegionDim.exe --exit`. It asks the running copy to exit exactly as the menu's **Exit** does, including restoring lighting after extra dim, and waits until it has gone. It returns exit code 0 when no copy is left running, including when none was running, or 1 if one is still running after 15 seconds.

LegionDim leaves brightness alone on an ordinary launch, except when restoring an interrupted extra-dim trial. It does not install a service, driver, scheduled task, or keyboard hook. It makes no network requests and does not require Legion Space or Legion Toolkit. It uses Windows' existing .NET Framework and HID APIs. It runs as the current user without requesting elevation.

Right-click the tray icon and select **Start with Windows** to toggle autostart. A check mark means it is enabled. It starts quietly in the tray when you sign in to your Windows account. This setting is off by default and does not require administrator rights. Turning it off removes only LegionDim's startup entry and leaves the current session running. Exiting the helper does not change the autostart setting.

Autostart uses the `LegionDim` value in `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`, pointing to this EXE's quoted full path. Keep the EXE in place; if you move it, run it from its new location and enable **Start with Windows** again to update the path.

Right-click the tray icon and open **Theme** to choose **Dark** (the default: white text on black) or **Light** (black text on white). It applies to the tray menu and its submenus. Every label, including the greyed **Fn arrows** line, is at 7:1 contrast or better against its background. The choice is saved as the `Theme` value in `HKEY_CURRENT_USER\Software\LegionDim` (0 Dark, 1 Light; Dark when unset). In Windows' high-contrast mode the menu uses your high-contrast colours instead.

Close Legion Space if it overrides the result. A host brightness write and Fn+Up share a controller event, so the helper cannot reliably distinguish an upward change made by another lighting application from Fn+Up. Fn+Space reports at the current brightness are ignored. Colours and effects are left alone.

The controller's global brightness also applies to the chassis lights. This helper cannot change the keyboard's global level independently of those lights.

## Device scope

The helper opens only these two vendor collections on `048D:C197`:

- `FF89:0007`: brightness feature report 7, 960 bytes.
- `FF99:0010`: brightness input report 5, 10 bytes.

It does not read the typing collection or use normal Up/Down keyboard hooks. The input worker blocks while idle and reconnects if the device disconnects. A successful connection is recorded in `LegionDim.log`; the file is capped at approximately 128 KiB.

The normal controls use brightness read (`0xCD`) and write (`0xCE`). The custom hardware levels are `0, 1, 6, 9`, corresponding to Lenovo's `0%, 20%, 70%, 100%` labels. Extra dim additionally uses the lighting-owner command (`0xAA`) and the `048D:C193` LampArray (`0059:0001`, 318 lamps on this unit). Its standard feature reports read array attributes (1), set a uniform color (5), and switch autonomous mode (6). Report 6 cannot be read back on this firmware. The original firmware lighting is restored by selecting that owner and returning the array to autonomous mode.

## Build and diagnostics

Run `build.ps1` in PowerShell to rebuild the supplied source. Stop the running tray helper before rebuilding.

Diagnostic arguments write results beside the EXE:

```powershell
.\LegionDim.exe --status          # Device collections and current brightness -> status.txt
.\LegionDim.exe --self-test       # Mapping checks without hardware -> self-test.txt
.\LegionDim.exe --hardware-check  # Writes the current level back, validates input echo/readback
.\LegionDim.exe --lighting-status # Read-only LampArray attributes -> lighting-status.txt
.\LegionDim.exe --lamp-map        # Read-only per-lamp key bindings and attributes -> lamp-map.csv
```

Do not run `--hardware-check` while the tray helper is running. It is intended for initial validation; it writes the same brightness value back, without intentionally changing the visible level. Errors are written to `error.txt` and the log.

Hardware access, same-level write/readback and vendor-event delivery were verified on this laptop. Live events from physical Fn presses also verified both complete directions: `0 -> 1 -> 6 -> 9 -> 6 -> 1 -> 0`. The visible output and any flash still require the user's assessment. Suspend/resume recovery has not been tested.

The tray brightness integration check (`BrightnessCheck.cs`) verified all ten menu choices against the keyboard's actual readback, synchronized check marks, rapid selections, and Fn+Up-style reports after menu writes. It restored the original brightness after testing. The menu renders are saved in `tray-menu.png` and `brightness-menu.png`. The deployed copy is `D:\Apps\KBBackLight\LegionDim.exe`; the source and build artifacts remain in `D:\Dev\KBBackLight`.

The extra-dim check (`ExtraDimCheck.cs`) verified accepted RGB-control commands, minimum native brightness readback, restoration of normal control and brightness, and a byte-for-byte unchanged saved lighting profile. An intentionally interrupted session recovered on the next launch. The menu check also verified selecting extra dim, returning to normal brightness, and restoration on Exit. Actual visible dimming still needs the user's assessment.

`ColorMapCheck.cs` verified the eleven requested keys against this unit's live light map and checked the highlight colors, now capped at 96. The menu integration check additionally exercised all four extra-dim modes, switching between them, normal-mode restoration, and Exit while Lower Spill was active. The stored profile remained unchanged. Attribute request/response reports (2 and 3) are read to resolve key bindings; range updates (5) are staged and committed together for the white base and colored keys. Actual appearance and readability require visual assessment.

Protocol references:

- [Exact-model Linux driver submission](https://lkml.indiana.edu/hypermail/linux/kernel/2611.3/09846.html)
- [Lenovo Legion Toolkit brightness controller](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit/blob/master/LenovoLegionToolkit.Lib/Controllers/SpectrumKeyboardBacklightController.cs)
- [Exact-model LampArray protocol submission](https://lkml.rescloud.iu.edu/hypermail/linux/kernel/2611.1/05049.html)

LegionDim is a local helper, not a Lenovo product.
