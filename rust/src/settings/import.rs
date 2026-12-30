//! First-run import. The RustyTouchpad profile is always read-only.

use super::{GestureSlot, Settings, from_value, to_json};
use serde_json::Value;
use std::fs::{self, File};
use std::io::{self, ErrorKind, Read, Write};
use std::path::Path;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ImportSource {
    Glide,
    RustyTouchpad,
}

pub(super) enum State {
    Ready(Settings, Option<Vec<u8>>),
    Pending,
    Blocked,
}

impl State {
    pub fn snapshot(&self) -> Settings {
        match self {
            Self::Ready(settings, _) => settings.clone(),
            _ => Settings { enabled: false, ..Settings::default() },
        }
    }
}

fn invalid(field: &str) -> io::Error {
    io::Error::new(ErrorKind::InvalidData, format!("invalid or unsupported settings: {field}"))
}

fn read(path: &Path) -> io::Result<Option<Vec<u8>>> {
    const LIMIT: u64 = 1024 * 1024;
    let file = match File::open(path) {
        Ok(file) => file,
        Err(e) if e.kind() == ErrorKind::NotFound => return Ok(None),
        Err(e) => return Err(e),
    };
    let mut bytes = Vec::new();
    file.take(LIMIT + 1).read_to_end(&mut bytes)?;
    if bytes.len() as u64 > LIMIT {
        return Err(invalid("file exceeds 1 MiB"));
    }
    Ok(Some(bytes))
}

fn json(bytes: &[u8]) -> io::Result<Value> {
    let v: Value = serde_json::from_slice(bytes.strip_prefix(b"\xef\xbb\xbf").unwrap_or(bytes))?;
    if !v.is_object() {
        return Err(invalid("expected an object"));
    }
    let legacy = ["Enabled", "OnlyShell", "PauseForTouch", "RustySwitcher", "PanelGlass", "ShowTrayIcon",
        "Swipe", "WindowSwipe", "DesktopSwipe", "Step", "PanelDelay", "Tap", "Bindings"]
        .iter().any(|key| v.get(key).is_some());
    let rust = ["version", "enabled", "gestures", "tuning", "hud", "switcher", "only_shell", "pause_for_touch", "show_tray_icon"]
        .iter().any(|key| v.get(key).is_some());
    if (legacy && rust) || (!legacy && !rust && v.as_object().is_some_and(|obj| !obj.is_empty())) {
        return Err(invalid("unknown or mixed profile"));
    }
    Ok(v)
}

fn version(v: &Value) -> io::Result<Option<u64>> {
    match v.get("version") {
        None => Ok(None),
        Some(n) => n.as_u64().filter(|n| (1..=5).contains(n)).map(Some).ok_or_else(|| invalid("version")),
    }
}

fn native(v: &Value) -> io::Result<Settings> {
    for key in ["enabled", "show_tray_icon", "only_shell", "pause_for_touch"] {
        if v.get(key).is_some_and(|val| !val.is_boolean()) {
            return Err(invalid(key));
        }
    }
    for key in ["gestures", "tuning", "hud", "switcher"] {
        if v.get(key).is_some_and(|val| !val.is_object()) {
            return Err(invalid(key));
        }
    }
    if let Some(bindings) = v.get("gestures").and_then(Value::as_object) {
        if bindings.values().any(|v| !v.is_string()) {
            return Err(invalid("gestures"));
        }
    }
    Ok(from_value(v))
}

fn decode(v: &Value, source: ImportSource) -> io::Result<Settings> {
    let ver = version(v)?;
    if ver == Some(5) && source == ImportSource::RustyTouchpad {
        return Err(invalid("RustyTouchpad version"));
    }
    let rust = ["enabled", "gestures", "tuning", "hud"].iter().any(|key| v.get(key).is_some());
    if ver.is_some() || rust {
        return native(v);
    }
    if source == ImportSource::RustyTouchpad {
        return Err(invalid("RustyTouchpad profile"));
    }
    legacy(v)
}

fn action(name: &str) -> &'static str {
    match name {
        "Windows" => "windows",
        "Desktop" => "show_desktop",
        "RestoreOrView" => "restore_or_view",
        "NextApp" => "next_app",
        "PrevApp" => "prev_app",
        "Search" => "quick_search",
        "NextDesk" => "next_desktop",
        "PrevDesk" => "prev_desktop",
        "Notifications" => "notifications",
        "Overview" => "overview",
        "Minimize" => "minimize_window",
        "Restore" => "restore_windows",
        "PlayPause" => "play_pause",
        "VolumeUp" => "volume_up",
        "VolumeDown" => "volume_down",
        "Mute" => "volume_mute",
        "Back" => "go_back",
        "Forward" => "go_forward",
        "NextTab" => "tab_next",
        "PrevTab" => "tab_previous",
        "Files" => "open_rustyfiles",
        _ => "none",
    }
}

fn legacy(v: &Value) -> io::Result<Settings> {
    use GestureSlot::*;
    let flag = |key: &str, default| match v.get(key) {
        None => Ok(default),
        Some(value) => value.as_bool().ok_or_else(|| invalid(key)),
    };
    let number = |key: &str, default: u32, min: u32, max: u32| match v.get(key) {
        None => Ok(default),
        Some(value) => value.as_f64()
            .filter(|n| n.fract() == 0.0 && *n >= min as f64 && *n <= max as f64)
            .map(|n| n as u32).ok_or_else(|| invalid(key)),
    };
    let mut s = Settings { gestures: super::Gestures::glide_162(), ..Settings::default() };
    s.enabled = flag("Enabled", true)?;
    s.only_shell = flag("OnlyShell", true)?;
    s.pause_for_touch = flag("PauseForTouch", true)?;
    s.show_tray_icon = flag("ShowTrayIcon", false)?;
    s.switcher.rusty_switcher = flag("RustySwitcher", true)?;
    s.switcher.panel_glass = flag("PanelGlass", false)?;
    s.switcher.start_mm = number("WindowSwipe", 3, 3, 20)? as f32;
    s.switcher.step_mm = number("Step", 10, 6, 35)? as f32;
    s.switcher.desktop_swipe_mm = number("DesktopSwipe", 6, 3, 30)? as f32;
    s.switcher.swipe_mm = number("Swipe", 10, 4, 30)? as f32;
    s.switcher.panel_delay_ms = number("PanelDelay", 35, 0, 300)?;
    s.tuning.tap_ms = number("Tap", 250, 100, 500)?;
    if let Some(value) = v.get("Bindings") {
        let bindings = value.as_object().ok_or_else(|| invalid("Bindings"))?;
        if bindings.values().any(|v| !v.is_string()) {
            return Err(invalid("Bindings"));
        }
        // A present dictionary replaces all ten bindings, even when it is empty.
        for (key, slot) in [
            ("Up3", ThreeUp), ("Down3", ThreeDown), ("Left3", ThreeLeft), ("Right3", ThreeRight), ("Tap3", Tap3),
            ("Up4", FourUp), ("Down4", FourDown), ("Left4", FourLeft), ("Right4", FourRight), ("Tap4", Tap4),
        ] {
            s.gestures.set(slot, action(bindings.get(key).and_then(Value::as_str).unwrap_or("")));
        }
        // Match the legacy fix for an old preset that issued desktop shortcuts twice.
        if v.get("DesktopSwipe").is_none() && s.gestures.get(FourLeft) == "next_desktop"
            && s.gestures.get(FourRight) == "prev_desktop"
        {
            s.gestures.set(FourLeft, "windows");
            s.gestures.set(FourRight, "windows");
        }
    }
    Ok(s)
}

fn write_new(path: &Path, bytes: &[u8]) -> io::Result<()> {
    let mut file = File::create_new(path)?;
    let result = file.write_all(bytes).and_then(|_| file.sync_all());
    drop(file);
    if result.is_err() {
        let _ = fs::remove_file(path);
    }
    result
}

fn backup(path: &Path, bytes: &[u8]) -> io::Result<()> {
    match write_new(path, bytes) {
        Err(e) if e.kind() == ErrorKind::AlreadyExists && read(path)?.as_deref() == Some(bytes) => Ok(()),
        other => other,
    }
}

pub(super) fn save(path: &Path, settings: Settings, original: Option<&[u8]>) -> io::Result<State> {
    use windows::core::HSTRING;
    use windows::Win32::Storage::FileSystem::MoveFileW;

    fs::create_dir_all(path.parent().ok_or_else(|| invalid("settings path"))?)?;
    let tmp = path.with_extension(format!("json.{}.tmp", std::process::id()));
    let bytes = to_json(&settings).into_bytes();
    write_new(&tmp, &bytes)?;
    let result: io::Result<()> = (|| {
        if let Some(before) = original {
            if read(path)?.as_deref() != Some(before) {
                return Err(invalid("settings changed on disk"));
            }
            fs::rename(&tmp, path)?;
        } else {
            // A file created by another writer since startup must win.
            unsafe { MoveFileW(&HSTRING::from(tmp.as_path()), &HSTRING::from(path))? };
        }
        Ok(())
    })();
    if let Err(e) = result {
        let _ = fs::remove_file(&tmp);
        return Err(e);
    }
    Ok(State::Ready(settings, Some(bytes)))
}

pub(super) fn open(path: &Path, choice: Option<ImportSource>) -> io::Result<State> {
    use ImportSource::*;
    let dir = path.parent().ok_or_else(|| invalid("settings path"))?;
    let profile = dir.parent().ok_or_else(|| invalid("profile"))?;
    let other_path = profile.join("rustytouchpad").join("settings.json");
    let original = read(path)?;
    let current = original.as_deref().map(json).transpose()?;
    if let Some(v) = current.as_ref() {
        if version(v)? == Some(5) {
            if choice.is_some() {
                return Err(invalid("settings changed during selection"));
            }
            return Ok(State::Ready(native(v)?, original));
        }
    }

    let other = read(&other_path)?;
    let source = match (original.is_some(), other.is_some(), choice) {
        (true, true, None) => return Ok(State::Pending),
        (true, true, Some(chosen)) => chosen,
        (_, _, Some(_)) => return Err(invalid("profile changed during selection")),
        (false, false, None) => return Ok(State::Ready(Settings::default(), None)),
        (true, false, None) => Glide,
        (false, true, None) => RustyTouchpad,
    };
    let settings = match source {
        Glide => decode(current.as_ref().ok_or_else(|| invalid("Glide"))?, Glide)?,
        RustyTouchpad => decode(&json(other.as_deref().ok_or_else(|| invalid("RustyTouchpad"))?)?, RustyTouchpad)?,
    };
    fs::create_dir_all(dir)?;
    if let Some(bytes) = &original {
        backup(&dir.join("settings.pre-v5.json.bak"), bytes)?;
    }
    if source == RustyTouchpad {
        if let Some(bytes) = &other {
            backup(&dir.join("rustytouchpad.pre-v5.json.bak"), bytes)?;
        }
    }
    if source == RustyTouchpad && read(&other_path)? != other {
        return Err(invalid("settings changed during import"));
    }
    save(path, settings, original.as_deref())
}

#[cfg(test)]
#[path = "import_tests.rs"]
mod tests;
