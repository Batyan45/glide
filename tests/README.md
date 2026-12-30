# Glide 1.6.2 compatibility checks

Run these commands on Windows from the repository root with PowerShell 7.4 or later.

```powershell
.\build.ps1 -Test -WindowsTest -DeviceTest
cargo test --manifest-path rust/Cargo.toml --locked --test upgrade_162 -- --ignored --nocapture
```

The first command builds the C# reference in `bin/`. To test a released copy, set
`GLIDE_TEST_162_EXE` to the full path of a trusted 1.6.2 executable before running Cargo.
Use the same Rust target as for the application build.

## Switcher traces

[The traces](switcher.json) feed the original recognizer, grid and focus retry selection together.
The first three contacts arrive at time zero. Coordinates are centroids in millimetres,
positive right and down. Each frame includes the expected zero-based selection.
Before `readyMs`, it records the initial card. The first ready frame sets the movement origin.
`keys` lists only arrows that reach the panel, excluding blocked moves at vertical edges.
A null `commit` means cancellation. Index zero is a valid selection of the current window
and must not trigger a focus retry.

Replay the same file when the Rust switcher accepts movement and lift events. No Windows
input is synthesized by these traces.

## Store handoff

Glide 1.6.2 checks .NET assembly metadata before it starts an update. A native Rust
executable fails this check. After installing 2.0, click **Open** in the rustyfiles
catalog once. The store changes `installed.json` without starting the new executable.

The opt-in test above runs a real 1.6.2 copy with gestures disabled in a temporary
profile. A managed 1.6.3 control first proves the watcher is active. The test then
opens a copy of the Rust test binary as `2.0.0/rfglide.exe`. It calls the same
handoff code as the application, deriving the profile identity and locating the
process itself. It checks stale and malformed store data, a graceful exit with
unchanged settings, a clean start, duplicate starts and a separate manual copy.

To check the old watcher against a trusted native executable without opening it, run
`./tests/UpgradeFrom162.ps1 -NativeExe <path>`. This mode sends the isolated exit
event itself. It does not test the native application's startup code.

### Release checks

The handoff is active only for a 2.x build named `rfglide.exe`. The 0.4 prototype
does not take over. Repeat the following checks with the packaged app before release.

- Open the selected build while 1.6.2 is running. Only enable input after the old
  process exits. A second 1.6.2 launch must yield to the running native build.
- With a disposable process that ignores the exit event, the new app must stop
  after five seconds. Change the selected version during the wait in a separate
  run and confirm the stale build exits.
- In a disposable Windows account, check that only an exact 1.6.2 store startup
  command follows the update. Missing and unrelated entries must remain untouched.
  A profile with `RUSTYFILES_CONFIG_DIR` skips the user's Run key entirely.

The isolated handoff probe alone does not run the settings importer. Test the
full application with a disposable profile before trying a live installation.

## Settings migration

The native app waits for the instance guard before reading settings. Use a fresh
absolute directory in `RUSTYFILES_CONFIG_DIR` for each case. Both source folders
belong under that directory. A normal installation uses `%APPDATA%` instead.

- Only `rfglide/settings.json` from Glide 1.6.x. Expect a byte-for-byte
  `rfglide/settings.pre-v5.json.bak`, then v5 at the original path. Check that
  `Enabled: false` survives and `Step` changes only `switcher.step_mm`.
- Only `rustytouchpad/settings.json` from v3 or v4. Keep the original and a copy
  at `rfglide/rustytouchpad.pre-v5.json.bak`. Check the HUD and action IDs.
- Both sources. Expect `rfglide.exe --send import` to return `pending`. Gestures
  and edits stay paused. Try `--send import glide` or `--send import rustytouchpad`
  on separate fixtures. Restarting after either choice should report `ready`.
- Damaged JSON, an unknown version or a conflicting backup. Expect `blocked`
  and no overwrite. Keep backups outside the test profile before uninstalling.

The launcher can check `settings::pending_import()`, pass `ImportSource::Glide`
or `ImportSource::RustyTouchpad` to `settings::choose_import`, then call
`crate::apply_settings()` and refresh controls on success. On error, keep the
picker open. Closing it without choosing leaves both files untouched.

The importer preserves assignments for actions that still need their Rust
implementation. They appear as pending. `windows` leaves the gesture to Windows,
while `none` records an explicit choice to do nothing.
