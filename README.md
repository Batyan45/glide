# Glide for rustyfiles

Glide brings three-finger app switching and desktop gestures to Windows Precision Touchpads when [rustyfiles](https://github.com/gelenmedya/rustyfiles) replaces Explorer. Flick to return to your last window, or keep your fingers down to choose a window in the rustyfiles switcher.

**Windows 11 x64** · **.NET Framework 4.8** · **MIT** · **Community add-on**

![Glide showing the five default three-finger actions](docs/images/gestures.png)

## Get started

1. In rustyfiles, open **Settings → Add-ons → Add-on store**. Refresh the list, find **Glide** by **Batyan45** and choose **Install**. Expand the card and choose **Open**.
2. In **General → Windows touchpad settings**, set three-finger **Swipes** to **Nothing** if Windows also handles them. For four-finger **Swipes**, choose **Switch desktops and show desktop**. Glide leaves these system settings under your control.
3. Select **Test mode** and try a swipe. Glide shows the recognized action without executing it. Windows and other gesture tools can still respond. Select **End test** to enable Glide actions.
4. Choose **Hide window** to keep gestures running in the background. To reopen settings, run `rfglide.exe` again or choose **Settings → Add-ons → Glide → Open** in rustyfiles. Both return to the running instance.

For a manual installation, extract the [x64 release ZIP](https://github.com/Batyan45/glide/releases/latest) to a permanent folder. Keep `rfglide.exe` and `rfglide_glass.dll` together and run `rfglide.exe` as your regular Windows user.

The tray icon is hidden by default. Enable **General → Show tray icon** to open settings with a double-click. **Start at sign-in** is independent of the icon.

Glide runs as a separate background process, following the [rustyfiles add-on model](https://github.com/gelenmedya/rustyfiles/blob/main/docs/addons.md). By default it waits for the rustyfiles shell and pauses while the Touch gesture agent is active.

## Default gestures

| Motion | Three fingers | Four fingers |
| --- | --- | --- |
| Left or right | Switch apps or navigate the window grid | Let Windows switch virtual desktops |
| Down | Show the desktop | Show the desktop |
| Up | Restore windows hidden by Glide, otherwise open the overview | Same as three fingers |
| Tap | rustyfiles search | Windows notifications, when available |

**Switch quickly.** A short, fast flick in either direction selects the first eligible window behind the active one. This often toggles between the last two apps. Always-on-top windows can affect that order.

**Choose a window.** Swipe horizontally and hold. Once the thumbnails appear, move left or right to select a window and up or down to change rows. Selection stops at the top and bottom. Lift to confirm or press Esc to cancel.

**Keep native desktop motion.** Leave both horizontal four-finger actions on **Windows default**. Windows controls the animation and the resistance at the edge, even with a single desktop on supported setups. Glide sends no extra desktop shortcut. If you remap these actions, check Windows for conflicting assignments.

![The four-finger settings leave left and right swipes to Windows](docs/images/desktops.png)

## Adjust the feel

The three-finger threshold starts at **3 mm**. Increase it if the switcher opens accidentally. **Window step** controls the distance between selections after the panel appears. Increase it if you skip cards.

The **35 ms** panel delay starts when the third finger lands. Fast flicks get up to **120 ms** to finish directly. Lifting early switches immediately. Set the delay to zero to open the panel as soon as the threshold is crossed. These values exclude the time rustyfiles takes to draw the window.

![Sensitivity settings showing swipe distances and timing](docs/images/sensitivity.png)

## Appearance and privacy

Glide follows the rustyfiles palette, font, text scale, material and language through `look.json`. The interface supports English, Russian, Turkish, German, Spanish, French and Simplified Chinese. Other languages fall back to English.

The optional HyperGlass module loads when the settings window requests that material. The swipe switcher has its own transparency setting, off by default. Physical Alt+Tab keeps its rustyfiles appearance.

![General settings with the tray icon off and the rustyfiles switcher on](docs/images/general.png)

Glide processes touchpad reports locally. It has no telemetry, network client or self-updater. It keeps the restore list in memory and saves preferences to `%APPDATA%\rfglide\settings.json`. The switcher uses a separate rustyfiles profile under `%LOCALAPPDATA%\rfglide\panel`. Glide reads the card count from the last entry in the preview log. If that entry is missing, unreadable or inconsistent with the panel size, Glide counts eligible windows instead.

## Compatibility

Tested with rustyfiles **1.3.4** and **1.3.5** as the shell on Windows 11 x64. A held swipe launches the rustyfiles `--switcher-preview` process. Focus transfer can briefly show the Windows wait cursor. The panel layout and command depend on rustyfiles internals. If the grid stops working after a rustyfiles update, turn off **rustyfiles window switcher** to use the compact Glide switcher for horizontal swipes.

If a gesture fires twice, set its Glide action to **Windows default** or disable the competing assignment in Windows. If an action does nothing, check **Test mode**, the shell status and the Touch pause setting.

Glide requires Windows Raw Input and the Windows shell. On a Mac, use [trackpad gestures in macOS](https://support.apple.com/en-us/102482) for Mission Control, App Exposé, Spaces and Show Desktop.

## Update or remove

Glide 1.6.2 fixes an issue on rustyfiles 1.3.5 where releasing a three-finger swipe could return you to the original window.

**Updating from 1.6.1** — In **rustyfiles → Settings → Add-ons**, choose **Update** for Glide, then **Open** once. Glide 1.6.2 asks the old instance to exit and takes over. Your gestures and sign-in preference carry over. The temporary list of minimized windows resets when the process restarts.

From 1.6.2 on, a running Glide in the standard Windows store folder watches its local `installed.json`. After rustyfiles verifies and installs a newer package, Glide starts that version between gestures. If Glide was closed or the change went unnoticed, choose **Open**. Manual installations stay independent.

To uninstall the store version, choose **Remove** in the same card.

For a manual update, reopen Glide, choose **Quit**, replace the extracted files in the same folder and run `rfglide.exe`.

For a manual uninstall, run `rfglide.exe --uninstall` and delete the extracted folder. This stops Glide and removes its own sign-in entry. To clear saved preferences and preview data, also delete the two Glide folders listed above. Windows touchpad preferences remain unchanged.

## Build on Windows

From the repository root in PowerShell, run the following to compile the executable and run the core tests.

```powershell
.\build.ps1 -Test
.\bin\rfglide.exe --test
```

The executable uses the Windows .NET Framework compiler and Windows metadata. The full release also builds the pinned [rf-glass](https://github.com/gelenmedya/rustyfiles/tree/a6a400dd01d6a84e8ed99ae21bbb7cd1bab77716/crates/rf-glass) dependency with Rust. See [testing](docs/TESTING.md) and [the rustyfiles add-on guidelines](https://github.com/gelenmedya/rustyfiles/blob/main/docs/addons.md).

## Debugging a gesture

Start with `--test` on the affected touchpad. If Glide is already running, this opens **Test mode** in that instance. To test a different build alongside it, use a [separate profile](catalog/README.md).

| Symptom | First check in the source tree |
| --- | --- |
| Missing or wrong gesture in Test mode | `src/Touchpad.cs` decodes contacts. `src/Gestures.cs` decides direction, distance and timing. Reproduce the motion in `tests/GestureTests.cs` before changing thresholds. |
| A flick is fast but a held swipe opens slowly | `src/Actions.cs` decides when to launch. `src/PanelStart.cs` starts the preview and `src/RfSwitcher.cs` waits for focus. Measure those stages separately. |
| Releasing a swipe returns to the original app | In rustyfiles 1.3.5 the preview can log a flash even on success. Check which window actually has focus. `RfSwitcher.CheckCommit` retries once if the preview exits back to the original window, the card count matches and no new input intervenes. |
| Selection jumps when the panel opens | Check the first movement after the preview gains focus. Compare `src/PanelGrid.cs` with the installed rustyfiles layout and run `tests/GridTests.cs` via `.\build.ps1 -Test`. |

Run `.\build.ps1 -Test -WindowsTest -DeviceTest` before a release. The window tests use an isolated desktop. After a settings change, run `.\build.ps1 -Preview` and review all four screenshots.

## License

[MIT](LICENSE.txt). Glide adapts touchpad handling from [Touch](https://github.com/SumirSeth/touch) and switcher behavior from rustyfiles. Their license notices and the HyperGlass dependency notices ship with the add-on.
