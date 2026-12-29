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

The opt-in Rust test runs the real 1.6.2 watcher in an isolated store. A small managed
1.6.3 control proves the watcher is active. The native candidate must leave 1.6.2 running
while another version is selected. Once selected, it still needs an explicit open because
1.6.2 checks .NET assembly metadata. The test launches a copy of the Rust test executable
as `2.0.0/rfglide.exe` and checks a graceful exit and unchanged settings.

To check the legacy watcher alone against an actual native build, use
`./tests/UpgradeFrom162.ps1 -NativeExe <path>`. This mode never opens the candidate itself.

The harness supplies the old PID and the isolated profile hash. A shipping app must locate
the matching process in the same session, derive its own profile identity and wait for exit
before enabling touchpad input. Startup migration and package installation are outside this test.
