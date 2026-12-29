# Glide 2.0 — Rust rewrite (phase 1 scaffold)

This directory is the starting point for **Glide 2.0**, the Rust add-on that merges
[RustyTouchpad](https://github.com/zaremohammadtaha-hub/rustytouchpad) and Glide into one touchpad gesture
add-on for RustyFiles. The plan, decisions and feature-parity checklist live in
[Batyan45/glide#2](https://github.com/Batyan45/glide/issues/2).

## What is here

The complete RustyTouchpad codebase (0.4.0 plus its app-icon commit `e2a4544`), copied unchanged:

- `src/` — native Win32 app: Precision Touchpad raw-input gesture engine, actions, HUD capsule, launcher,
  `look.json`, tray icon, settings, single-instance pipe, volume/brightness/media, Show Desktop.
- `build.rs` + `assets/rustytouchpad.ico` — embeds the multi-size application icon into the executable with
  no external tools or crates.
- `Cargo.toml`, `Cargo.lock` — only `windows` 0.62 and `serde_json`.
- `LICENSE`, `THIRD_PARTY_NOTICES.md` — MIT, and the notices for `SumirSeth/touch` and RustyFiles' Show
  Desktop rules.

It still builds as `rustytouchpad.exe` with RustyTouchpad's names and data folders on purpose: nothing is
half-renamed in this scaffold.

## Checks

`windows-latest` CI runs these once `rust/Cargo.toml` exists (`.github/workflows/checks.yml`):

```powershell
cargo test --manifest-path rust/Cargo.toml --workspace --locked
rustup target add aarch64-pc-windows-msvc
cargo check --manifest-path rust/Cargo.toml --workspace --locked --target aarch64-pc-windows-msvc
```

Both pass locally on this commit (59 unit tests; ARM64 check clean). A local release build:

```powershell
cargo build --manifest-path rust/Cargo.toml --release --locked
```

## What comes next (follow-up PRs)

- **Identity:** rename the crate, binary, window classes, pipe, and data folders to Glide, version 2.0.0.
- **Settings:** make `%APPDATA%\rfglide\settings.json` the merged home, import RustyTouchpad's v4 settings on
  first run, and offer a choice when both exist.
- **Glide behaviour to port:** interactive three-finger switcher/grid (3 mm start, 10 mm window step, 35 ms
  panel delay from the third finger landing, up to 120 ms for a quick flick, movement and lift events, no
  distance counted while the panel opens), quick flicks, desktop management and restore list, Test mode,
  wait-for-shell/pause, look.json languages, tray/sign-in behaviour, and whatever the RustyFiles side offers
  from [gelenmedya/rustyfiles#4345](https://github.com/gelenmedya/rustyfiles/issues/4345) with the
  `--switcher-preview` fallback until then.
- **Defaults and UI:** leave two-finger and horizontal four-finger swipes to Windows by default; offer the
  volume/brightness controls as an optional preset; merge the launcher, HUD and Glide's settings/Test mode.
- **Upgrade:** test RustyFiles' store update from the C# 1.6.2 package (which checks for a .NET assembly in
  `src/StoreUpdate.cs`) to the native executable, then package x64 + ARM64 for the release.
