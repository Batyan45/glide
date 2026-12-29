//! Exercise the shipping handoff inside a disposable store.
#![cfg(windows)]

#[allow(dead_code)]
#[path = "../src/profile.rs"]
mod profile;
#[path = "../src/glide_162.rs"]
mod glide_162;

use std::env;
use std::path::{Path, PathBuf};
use std::process::Command;

#[test]
fn only_the_native_glide_build_can_take_over() {
    let exe = Path::new("rfglide.exe");
    assert!(glide_162::is_glide("2.0.0", exe));
    assert!(!glide_162::is_glide("0.4.0", exe));
    assert!(!glide_162::is_glide("2.0.0", Path::new("rustytouchpad.exe")));
}

fn open_from_store(exe: &Path) {
    let profile = PathBuf::from(env::var_os("RUSTYFILES_CONFIG_DIR").unwrap());
    assert!(profile.starts_with(env::temp_dir()));
    assert!(profile.file_name().unwrap().to_string_lossy().starts_with("Glide-upgrade-"));
    assert_eq!(exe, profile.join("addons/rfglide/2.0.0/rfglide.exe"));
    let result = glide_162::acquire("2.0.0");
    match env::var("GLIDE_TEST_EXPECT").unwrap().as_str() {
        "blocked" => assert!(result.is_err(), "an unselected or unsafe build took over"),
        "ready" => {
            let guard = result.unwrap().expect("handoff skipped");
            assert!(guard.startup_source.is_none());
            assert!(glide_162::acquire("2.0.0").is_err(), "duplicate instance admitted");
        }
        _ => panic!("unknown handoff expectation"),
    }
}

#[test]
#[ignore = "Needs the Windows desktop, PowerShell 7.4+ and a built or installed Glide 1.6.2"]
fn upgrade_from_162() {
    let exe = env::current_exe().unwrap();
    if exe.file_name().unwrap() == "rfglide.exe" {
        open_from_store(&exe);
        return;
    }
    let root = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
    let mut host = Command::new("pwsh.exe");
    host.args(["-NoProfile", "-NonInteractive", "-File"])
        .arg(root.join("tests/UpgradeFrom162.ps1"))
        .arg("-NativeExe")
        .arg(exe)
        .arg("-OpenProbe");
    if let Some(legacy) = env::var_os("GLIDE_TEST_162_EXE") {
        host.arg("-Glide162").arg(legacy);
    }
    assert!(host.status().unwrap().success());
}
