use super::*;
use super::ImportSource::{Glide, RustyTouchpad};
use GestureSlot::*;
use std::path::PathBuf;
use std::sync::atomic::{AtomicUsize, Ordering};

struct Profile {
    root: PathBuf,
    glide: PathBuf,
    touch: PathBuf,
}

impl Profile {
    fn new() -> Self {
        static NEXT: AtomicUsize = AtomicUsize::new(0);
        let root = std::env::temp_dir().join(format!("Glide тест {} {}", std::process::id(), NEXT.fetch_add(1, Ordering::Relaxed)));
        fs::create_dir(&root).unwrap();
        let glide = root.join("rfglide/settings.json");
        let touch = root.join("rustytouchpad/settings.json");
        fs::create_dir(glide.parent().unwrap()).unwrap();
        fs::create_dir(touch.parent().unwrap()).unwrap();
        Self { root, glide, touch }
    }

    fn open(&self) -> io::Result<State> {
        open(&self.glide, None)
    }
}

impl Drop for Profile {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.root);
    }
}

#[test]
fn glide_import_preserves_disabled_state_thresholds_and_backup_bytes() {
    let p = Profile::new();
    let before = "\u{feff}".to_string() + r#"{
        "Enabled":false, "OnlyShell":false, "PauseForTouch":false, "ShowTrayIcon":true,
        "RustySwitcher":false, "PanelGlass":true, "Swipe":30, "WindowSwipe":3.0,
        "Step":35, "DesktopSwipe":7, "PanelDelay":0, "Tap":217
    }"#;
    fs::write(&p.glide, &before).unwrap();
    let s = p.open().unwrap().snapshot();
    assert!(!s.enabled && !s.only_shell && !s.pause_for_touch && s.show_tray_icon);
    assert!(!s.switcher.rusty_switcher && s.switcher.panel_glass);
    assert_eq!((s.switcher.start_mm, s.switcher.step_mm, s.switcher.panel_delay_ms), (3.0, 35.0, 0));
    assert_eq!((s.switcher.swipe_mm, s.switcher.desktop_swipe_mm), (30.0, 7.0));
    assert_eq!((s.tuning.step_mm, s.tuning.tap_ms), (1.5, 217));
    assert_eq!(s.gestures.get(ThreeLeft), "prev_app");
    assert_eq!(s.gestures.get(ThreeRight), "next_app");
    assert_eq!(s.gestures.get(ThreeUp), "restore_or_view");
    assert_eq!(s.gestures.get(Tap2), "none");
    assert_eq!(s.gestures.get(Tap3Double), "none");
    for slot in [TwoUp, TwoDown, TwoLeft, TwoRight, FourLeft, FourRight] {
        assert_eq!(s.gestures.get(slot), "windows");
    }
    assert_eq!(fs::read(p.root.join("rfglide/settings.pre-v5.json.bak")).unwrap(), before.as_bytes());
    let bytes = fs::read(&p.glide).unwrap();
    assert_eq!(json(&bytes).unwrap()["version"], 5);
    fs::write(&p.touch, b"invalid").unwrap();
    assert_eq!(p.open().unwrap().snapshot(), s);
    assert_eq!(fs::read(&p.glide).unwrap(), bytes);
}

#[test]
fn bindings_replace_defaults_and_only_the_old_desktop_preset_is_corrected() {
    let mut v = serde_json::json!({"Bindings":{"Left4":"NextDesk","Right4":"PrevDesk","Up3":"Files","Down3":"unknown"}});
    let s = legacy(&v).unwrap();
    assert_eq!(s.gestures.get(ThreeLeft), "none");
    assert_eq!(s.gestures.get(ThreeDown), "none");
    assert_eq!(s.gestures.get(ThreeUp), "open_rustyfiles");
    assert_eq!(s.gestures.get(FourLeft), "windows");
    assert_eq!(s.gestures.get(FourRight), "windows");
    v["DesktopSwipe"] = 6.into();
    let s = legacy(&v).unwrap();
    assert_eq!(s.gestures.get(FourLeft), "next_desktop");
    assert_eq!(s.gestures.get(FourRight), "prev_desktop");
    let s = legacy(&serde_json::json!({"Bindings": {}})).unwrap();
    assert_eq!(s.gestures.get(FourLeft), "none");
    assert_eq!(s.gestures.get(Tap3), "none");
}

#[test]
fn both_sources_require_a_choice_and_neither_is_lost() {
    for choice in [Glide, RustyTouchpad] {
        let p = Profile::new();
        let original = br#"{"Enabled":false,"Bindings":{"Tap3":"Mute"}}"#;
        let other = br#"{"version":4,"gestures":{"tap3":"copy"},"tuning":{"step_mm":4.5}}"#;
        fs::write(&p.glide, original).unwrap();
        fs::write(&p.touch, other).unwrap();
        let pending = p.open().unwrap();
        assert!(matches!(pending, State::Pending));
        assert!(!pending.snapshot().enabled);
        assert_eq!(fs::read(&p.glide).unwrap(), original);
        assert!(!p.root.join("rfglide/settings.pre-v5.json.bak").exists());
        let s = open(&p.glide, Some(choice)).unwrap().snapshot();
        assert_eq!(s.gestures.get(Tap3), if choice == Glide { "volume_mute" } else { "copy" });
        assert_eq!(s.enabled, choice == RustyTouchpad);
        assert_eq!(fs::read(p.root.join("rfglide/settings.pre-v5.json.bak")).unwrap(), original);
        assert_eq!(fs::read(&p.touch).unwrap(), other);
        assert_eq!(p.open().unwrap().snapshot(), s);
    }
}

#[test]
fn old_rustytouchpad_remains_intact_with_its_own_defaults() {
    for version in [3, 4] {
        let p = Profile::new();
        let original = format!(r#"{{"version":{version},"enabled":false,"hud":{{"show":false,"one_capsule":true}},"tuning":{{"step_mm":2.5}}}}"#);
        fs::write(&p.touch, &original).unwrap();
        let s = p.open().unwrap().snapshot();
        assert!(!s.enabled && !s.hud.show);
        assert_eq!(s.gestures.get(FourLeft), "brightness_down");
        assert_eq!(s.gestures.get(Tap2), "play_pause");
        assert_eq!((s.tuning.step_mm, s.switcher.step_mm), (2.5, 10.0));
        assert_eq!(fs::read(&p.touch).unwrap(), original.as_bytes());
        assert_eq!(fs::read(p.root.join("rfglide/rustytouchpad.pre-v5.json.bak")).unwrap(), original.as_bytes());
        assert_eq!(p.open().unwrap().snapshot(), s);
    }
}

#[test]
fn missing_profiles_do_not_create_files_or_read_other_profiles() {
    let p = Profile::new();
    let active = Profile::new();
    fs::write(&active.touch, r#"{"version":4,"enabled":false}"#).unwrap();
    let s = p.open().unwrap().snapshot();
    assert!(s.enabled);
    assert!(!p.glide.exists());
    assert_eq!(s.gestures.get(FourRight), "windows");
    assert_eq!(s.gestures.get(TwoUp), "windows");
    assert!(!active.glide.exists());
}

#[test]
fn reject_damaged_mixed_or_future_profiles_without_saving() {
    let p = Profile::new();
    for bad in ["", "{", "[]", r#"{"Step":5}"#, r#"{"Tap":200.5}"#, r#"{"Step":36}"#,
        r#"{"Enabled":"false"}"#, r#"{"Bindings":{"Tap3":0}}"#, r#"{"version":6}"#,
        r#"{"version":4,"Enabled":false}"#, r#"{"other":"profile"}"#, r#"{"version":5,"gestures":0}"#] {
        fs::write(&p.glide, bad).unwrap();
        assert!(p.open().is_err(), "{bad}");
        assert_eq!(fs::read(&p.glide).unwrap(), bad.as_bytes());
    }
    assert!(!p.root.join("rfglide/settings.pre-v5.json.bak").exists());
    assert!(!State::Blocked.snapshot().enabled);
}

#[test]
fn existing_backup_and_concurrent_changes_are_never_overwritten() {
    let p = Profile::new();
    let backup = p.root.join("rfglide/settings.pre-v5.json.bak");
    fs::write(&backup, b"previous").unwrap();
    fs::write(&p.glide, b"{}").unwrap();
    assert!(p.open().is_err());
    assert_eq!(fs::read(backup).unwrap(), b"previous");
    assert_eq!(fs::read(&p.glide).unwrap(), b"{}");
    assert!(save(&p.glide, Settings::default(), None).is_err());
    assert!(save(&p.glide, Settings::default(), Some(b"other")).is_err());
    assert_eq!(fs::read(&p.glide).unwrap(), b"{}");
}

#[test]
fn a_stale_choice_cannot_replace_a_new_profile() {
    let p = Profile::new();
    fs::write(&p.glide, r#"{"Enabled":false}"#).unwrap();
    fs::write(&p.touch, r#"{"version":4}"#).unwrap();
    assert!(matches!(p.open().unwrap(), State::Pending));
    let replacement = br#"{"version":5,"enabled":false}"#;
    fs::write(&p.glide, replacement).unwrap();
    assert!(open(&p.glide, Some(RustyTouchpad)).is_err());
    assert_eq!(fs::read(&p.glide).unwrap(), replacement);
    assert!(!p.root.join("rfglide/settings.pre-v5.json.bak").exists());
}

#[test]
fn editing_after_import_keeps_window_and_level_steps_separate() {
    let p = Profile::new();
    fs::write(&p.glide, r#"{"WindowSwipe":3,"Step":13,"Bindings":{"Left3":"PrevApp","Right4":"Windows"}}"#).unwrap();
    let State::Ready(mut s, original) = p.open().unwrap() else { panic!("import not ready") };
    s.tuning.step_mm = 4.5;
    save(&p.glide, s, original.as_deref()).unwrap();
    let saved = p.open().unwrap().snapshot();
    assert_eq!((saved.switcher.start_mm, saved.switcher.step_mm, saved.tuning.step_mm), (3.0, 13.0, 4.5));
    assert_eq!(saved.gestures.get(ThreeLeft), "prev_app");
    assert_eq!(saved.gestures.get(FourRight), "windows");
}
