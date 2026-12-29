# Glide 2.0 — Rust rewrite

This directory holds **Glide 2.0**, the Rust add-on that merges
[RustyTouchpad](https://github.com/zaremohammadtaha-hub/rustytouchpad) and Glide into one touchpad gesture add-on
for RustyFiles. The plan, decisions and feature-parity checklist live in
[Batyan45/glide#2](https://github.com/Batyan45/glide/issues/2).

## What is here

- `src/` — native Win32 app: Precision Touchpad raw-input gesture engine, actions, HUD capsule, launcher,
  `look.json`, tray icon, settings, instance events, `--send` pipe, volume/brightness/media, Show Desktop.
- `src/profile.rs` — profile isolation and paths, following Glide's store/test layout:
  - `RUSTYFILES_CONFIG_DIR` set → an isolated profile: settings and log live in `<profile>\rfglide`, and the
    instance names and command pipe carry the same profile hash suffix Glide 1.6.x uses
    (`Local\RfGlide.65ab38b4-afa3-4150-86ae-d4543f3487cd.<95-char-suffix>.`, computed from the full path upper-cased
    through the invariant locale and SHA-256 hashed).
  - not set → the live profile: settings in `%APPDATA%\rfglide\settings.json`, log in
    `%LOCALAPPDATA%\rfglide\rfglide.log`, instance `Local\RfGlide.65ab38b4-afa3-4150-86ae-d4543f3487cd.`
- `src/glide_162.rs` — the one-time handoff from the C# Glide 1.6.2 store build: checks the store selection, profile,
  session and exact paths, asks the running 1.6.2 process to exit and waits up to five seconds, holding the
  single-instance mutex (`…one`) while this build runs. If the old process stays alive or the selection changed, the
  new build backs out.
- `src/instance.rs` — the `open`, `test` and `exit` events the running copy listens on (the names Glide 1.6.x and the
  store handoff use) and the helpers that check whether this profile's mutex is free or signal its events. A second
  start signals `open` (or `test`) unless it was started with `--background`; `--uninstall` signals `exit`, waits on
  this profile's mutex, skips the Run key when isolated, and removes only this profile's settings/log.
- `src/startup.rs` — Glide's `RustyFiles.Glide` Run value with `"<exe>" --background`; `follow_update(old)` moves an
  entry that still names the 1.6.2 store executable to this build after the handoff; `set_enabled` refuses to
  overwrite a value owned by another copy; isolated profiles never touch the Run key.
- `src/settings.rs` — Glide's settings file, profile-aware; the merged schema (v5 with a `switcher` section) and the
  importer from Glide 1.6.x / RustyTouchpad are the next PR.
- `build.rs` + `assets/rustytouchpad.ico` — embeds the multi-size application icon into the executable with no external
  tools or crates.
- `Cargo.toml`, `Cargo.lock` — crate `rfglide` 2.0.0; only `windows` 0.62 and `serde_json`.
- `LICENSE`, `THIRD_PARTY_NOTICES.md` — MIT, and the notices for `SumirSeth/touch` and RustyFiles' Show Desktop rules.

The C# Glide 1.6.2 app is still in `src/` beside this folder so both can be run and compared on `rust-2.0`.

## Checks

`windows-latest` CI runs these once `rust/Cargo.toml` exists (`.github/workflows/checks.yml`):

```powershell
cargo test --manifest-path rust/Cargo.toml --workspace --locked
rustup target add aarch64-pc-windows-msvc
cargo check --manifest-path rust/Cargo.toml --workspace --locked --target aarch64-pc-windows-msvc
```

Both pass locally on this commit (64 unit tests; the `upgrade_162` integration test adds 5 passing tests and the
opt-in `upgrade_from_162` handoff test, which needs the desktop, PowerShell 7.4 and a built Glide 1.6.2; ARM64 check
clean). A local release build:

```powershell
cargo build --manifest-path rust/Cargo.toml --release --locked
```

It produces `rust/target/release/rfglide.exe` with the embedded icon.

## What comes next (follow-up PRs)

- **Merged settings:** keep the 18 slot IDs and the `gestures`, `tuning` and `hud` sections; bump the JSON to v5 and
  add `switcher` (`start_mm` 3, `step_mm` 10, `panel_delay_ms` 35) so the switcher's distances stay separate from
  volume/brightness. Read Glide 1.6.x's `rfglide\settings.json` (`Enabled`, `Bindings`, …) and RustyTouchpad's v4
  file, back up and write the chosen settings to `rfglide\settings.json`, and add the launcher's source picker when
  both exist.
- **Glide behaviour to port:** interactive three-finger switcher/grid (3 mm start, 10 mm window step, 35 ms panel
  delay from the third finger landing, up to 120 ms for a quick flick, movement and lift events, no distance counted
  while the panel opens, first ready frame as the new origin), replaying the five traces in `tests/switcher.json`;
  quick flicks, desktop management and restore list, Test mode, wait-for-shell/pause, look.json languages, tray/sign-in
  behaviour, and whatever the RustyFiles side offers from
  [gelenmedya/rustyfiles#4345](https://github.com/gelenmedya/rustyfiles/issues/4345) with the `--switcher-preview`
  fallback until then.
- **Defaults and UI:** leave two-finger and horizontal four-finger swipes to Windows by default; offer the
  volume/brightness controls as an optional preset; merge the launcher, HUD and Glide's settings/Test mode.
- **Release:** repeat the release checks from `tests/README.md` with the final package (including a real sign-in test
  in a disposable Windows account), then package x64 + ARM64.
