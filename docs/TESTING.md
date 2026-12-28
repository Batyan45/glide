# Windows tests

Build on Windows x64 from a local checkout. The test harness uses .NET Framework 4.8, Windows metadata and WinForms. No administrator privileges are required.

| PowerShell command | Coverage |
| --- | --- |
| `.\build.ps1 -Test` | Gesture traces, rapid flicks, grid boundaries, missing or changed preview logs, window count fallback, interrupted actions, settings migrations, HID packet validation, all seven languages, English fallback and the Windows hand cursor |
| `.\build.ps1 -WindowsTest` | Test windows on an isolated Win32 desktop, settings controls, minimize and restore, exclusions and DWM thumbnails |
| `.\build.ps1 -DeviceTest` | Raw Input registration and synthetic HID reports built with a connected touchpad’s descriptor when available |
| `.\build.ps1 -Preview` | Rebuild the four English screenshots in `docs/images` from the settings form with `tests/preview.json` |

The preview fixture sets the shell status and uses a generic device label. It contains no local file paths, user names or window titles. The images show the client area, so the frame and native window material may differ on screen.

## Manual release checks

- Start a store copy of 1.6.1 in a disposable profile. Install 1.6.2 beside it and choose **Open** once. Verify a single new process, the same preferences and no duplicate after a second launch.
- With 1.6.2 running in the background, simulate a newer build in the same store. Point `installed.json` at that build and verify it takes over without opening settings. Repeat with a malformed version, another executable and a downgrade. None may replace the running process.

- With three ordinary apps open, alternate a quick flick, a held swipe to the previous app and a held swipe to a third card. Check the foreground window after release. On rustyfiles 1.3.5 a flash message in the preview log can also appear after a successful switch.
- Repeat with Escape, a click into another app, a desktop change and a closed target. Glide must never pull focus back after cancellation. Check an always-on-top window and an incomplete final row.

- Verify the settings cursor follows the Windows pointer scheme on a high-DPI screen. Confirm that number fields retain their text cursor.
- Try a quick three-finger flick and a held swipe. Check that the top and bottom rows stop, horizontal navigation wraps, and Esc cancels.
- Swipe down and up. Confirm that only windows minimized by Glide return. Try a four-finger horizontal swipe at a desktop boundary and between two desktops.
- With a new profile or a profile from an older version, check that the tray icon starts hidden. Hide the window, reopen Glide and check that the same process shows settings. Enable **Show tray icon**, reopen by double-clicking the icon, then restart Glide and check that the choice persists.
- On an isolated profile, repeat the reopen check after closing the settings window with the title bar and after sending `WM_CLOSE` directly to the test window. A direct close can dispose the form while Glide keeps running.
- Change rustyfiles language, accent, font, text size and material while the settings window is open and while it is hidden. Check HyperGlass with a compatible GPU and the Acrylic fallback.
- Test Install, Open, Update and Remove in rustyfiles. Confirm that sign-in is opt-in and that `--uninstall` removes only the matching Glide entry.

## Measuring the background process

In PowerShell 7.4 or later, use the following command in a source checkout.

```powershell
.\bench\Measure-Glide.ps1 -Executable .\bin\rfglide.exe -Warmup 4 -Seconds 12
```

The benchmark uses a separate test profile. Results in `bench/run-*` include local paths and are excluded from Git.

On Windows 11 x64 build 28000.3782 with rustyfiles 1.3.4, a previous comparison measured 37.05 MiB total working set and 6.73 MiB private working set for Glide 1.5.0. Glide 1.6.0 measured 29.07 MiB and 4.54 MiB respectively. Those medians describe idle tray processes with the settings and switcher closed. They exclude the rustyfiles preview process, GPU allocations and live HyperGlass rendering. Measure again for the release candidate on your own hardware.
