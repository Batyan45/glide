//! End-to-end probe for opening a native update from the store while Glide 1.6.2 is running.
#![cfg(windows)]

use std::env;
use std::fs;
use std::os::windows::ffi::OsStringExt;
use std::os::windows::io::{AsRawHandle, FromRawHandle, OwnedHandle};
use std::path::{Path, PathBuf};
use std::process::Command;

use windows::core::{HSTRING, PWSTR};
use windows::Win32::Foundation::{HANDLE, WAIT_OBJECT_0, WAIT_TIMEOUT};
use windows::Win32::System::Threading::{
    OpenEventW, OpenProcess, QueryFullProcessImageNameW, SetEvent, WaitForSingleObject,
    EVENT_MODIFY_STATE, PROCESS_NAME_WIN32, PROCESS_QUERY_LIMITED_INFORMATION, PROCESS_SYNCHRONIZE,
};

// The test host supplies the PID and isolated event suffix. Never address the live profile.
fn open_from_store(exe: &Path) {
    let profile = PathBuf::from(env::var_os("RUSTYFILES_CONFIG_DIR").unwrap());
    assert!(profile.starts_with(env::temp_dir()));
    assert!(profile
        .file_name()
        .unwrap()
        .to_string_lossy()
        .starts_with("Glide-upgrade-"));
    let store = profile.join("addons/rfglide");
    let manifest: serde_json::Value =
        serde_json::from_slice(&fs::read(store.join("installed.json")).unwrap()).unwrap();
    if manifest["version"] != "2.0.0" || manifest["exe"] != "rfglide.exe" {
        return;
    }
    assert_eq!(exe, store.join("2.0.0/rfglide.exe"));

    let pid = env::var("GLIDE_TEST_OLD_PID").unwrap().parse().unwrap();
    let suffix = env::var("GLIDE_TEST_PROFILE_HASH").unwrap();
    assert_eq!(suffix.len(), 95);
    assert!(suffix
        .split('-')
        .all(|s| s.len() == 2 && s.bytes().all(|b| b.is_ascii_hexdigit())));
    let name = HSTRING::from(format!(
        r"Local\RfGlide.65ab38b4-afa3-4150-86ae-d4543f3487cd.{suffix}.exit"
    ));

    // Keep the same process handle for the path check and the wait. PID reuse must not redirect the wait.
    unsafe {
        let old = OpenProcess(
            PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SYNCHRONIZE,
            false,
            pid,
        )
        .unwrap();
        let old = OwnedHandle::from_raw_handle(old.0);
        let handle = HANDLE(old.as_raw_handle());
        let mut path = [0u16; 32768];
        let mut len = path.len() as u32;
        QueryFullProcessImageNameW(handle, PROCESS_NAME_WIN32, PWSTR(path.as_mut_ptr()), &mut len)
            .unwrap();
        let image = PathBuf::from(std::ffi::OsString::from_wide(&path[..len as usize]));
        assert_eq!(image, store.join("1.6.2/rfglide.exe"));
        assert_eq!(WaitForSingleObject(handle, 0), WAIT_TIMEOUT);
        let exit = OpenEventW(EVENT_MODIFY_STATE, false, &name).unwrap();
        let exit = OwnedHandle::from_raw_handle(exit.0);
        SetEvent(HANDLE(exit.as_raw_handle())).unwrap();
        assert_eq!(WaitForSingleObject(handle, 5000), WAIT_OBJECT_0);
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
