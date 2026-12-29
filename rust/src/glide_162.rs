//! One-time handoff from the .NET store build. No watcher runs after startup.

use std::env;
use std::ffi::OsString;
use std::fs;
use std::io::{self, Read};
use std::os::windows::ffi::OsStringExt;
use std::os::windows::fs::MetadataExt;
use std::os::windows::io::{AsRawHandle, FromRawHandle, OwnedHandle};
use std::path::{self, Path, PathBuf};

use windows::core::{HSTRING, PWSTR};
use windows::Win32::Foundation::{
    GetLastError, ERROR_ALREADY_EXISTS, HANDLE, WAIT_OBJECT_0, WAIT_TIMEOUT,
};
use windows::Win32::Storage::FileSystem::FILE_ATTRIBUTE_REPARSE_POINT;
use windows::Win32::System::RemoteDesktop::{
    ProcessIdToSessionId, WTSEnumerateProcessesW, WTSFreeMemory,
};
use windows::Win32::System::Threading::{
    CreateMutexW, OpenEventW, OpenProcess, QueryFullProcessImageNameW, SetEvent, WaitForSingleObject,
    EVENT_MODIFY_STATE, PROCESS_NAME_WIN32, PROCESS_QUERY_LIMITED_INFORMATION, PROCESS_SYNCHRONIZE,
};

use crate::profile;

const EXE: &str = "rfglide.exe";

pub struct Handoff {
    // 1.6.2 checks whether the mutex exists, not which thread owns it.
    _instance: OwnedHandle,
    pub startup_source: Option<PathBuf>,
}

pub fn is_glide(version: &str, exe: &Path) -> bool {
    version.starts_with("2.") && exe.file_name().is_some_and(|n| n.eq_ignore_ascii_case(EXE))
}

fn check_entry(file: &Path) -> io::Result<()> {
    if fs::symlink_metadata(file)?.file_attributes() & FILE_ATTRIBUTE_REPARSE_POINT.0 != 0 {
        return Err(io::Error::other("unexpected store link"));
    }
    Ok(())
}

fn check_selection(root: &Path, version: &str, exe: &Path) -> io::Result<()> {
    let dir = root.join(version);
    let selected = dir.join(EXE);
    let manifest = root.join("installed.json");
    for entry in [root, &dir, &selected, &manifest] {
        check_entry(entry)?;
    }
    if !profile::same_path(exe, &selected)
        && !(profile::same_path(exe, &root.join("current").join(EXE))
            && profile::same_path(&exe.canonicalize()?, &selected.canonicalize()?))
    {
        return Err(io::Error::other("wrong Glide install directory"));
    }
    let mut data = Vec::new();
    fs::File::open(manifest)?.take(4097).read_to_end(&mut data)?;
    if data.len() > 4096 {
        return Err(io::Error::other("oversized store manifest"));
    }
    let entry: serde_json::Value = serde_json::from_slice(&data)?;
    if entry["version"] != version || entry["exe"] != EXE {
        return Err(io::Error::other("this build is not selected by RustyFiles"));
    }
    Ok(())
}

fn session_id(pid: u32) -> io::Result<u32> {
    let mut session = 0;
    unsafe { ProcessIdToSessionId(pid, &mut session)? };
    Ok(session)
}

fn previous_process(expected: &Path) -> io::Result<OwnedHandle> {
    let me = std::process::id();
    let session = session_id(me)?;
    let mut entries = std::ptr::null_mut();
    let mut count = 0;
    let mut pids = Vec::new();
    unsafe {
        WTSEnumerateProcessesW(None, 0, 1, &mut entries, &mut count)?;
        for i in 0..count {
            let p = &*entries.add(i as usize);
            if p.SessionId == session && p.ProcessId != me && !p.pProcessName.is_null()
                && p.pProcessName.to_string().is_ok_and(|s| s.eq_ignore_ascii_case(EXE))
            {
                pids.push(p.ProcessId);
            }
        }
        WTSFreeMemory(entries.cast());
    }

    let mut found = None;
    let mut path = vec![0u16; 32768];
    for pid in pids {
        let rights = PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SYNCHRONIZE;
        let process = unsafe { OwnedHandle::from_raw_handle(OpenProcess(rights, false, pid)?.0) };
        let mut len = path.len() as u32;
        unsafe {
            QueryFullProcessImageNameW(HANDLE(process.as_raw_handle()), PROCESS_NAME_WIN32,
                PWSTR(path.as_mut_ptr()), &mut len)?;
        }
        let image = PathBuf::from(OsString::from_wide(&path[..len as usize]));
        if profile::same_path(&image, expected) && session_id(pid)? == session {
            if found.is_some() {
                return Err(io::Error::other("ambiguous Glide 1.6.2 process"));
            }
            found = Some(process);
        }
    }
    found.ok_or_else(|| io::Error::other("another Glide instance owns this profile"))
}

pub fn acquire(version: &str) -> io::Result<Option<Handoff>> {
    let exe = env::current_exe()?;
    if !is_glide(version, &exe) {
        return Ok(None);
    }
    let isolated = profile::isolated_profile();
    let (root, instance) = if let Some(dir) = &isolated {
        let dir = path::absolute(dir)?;
        (dir.join("addons").join("rfglide"), profile::instance_name_for(Some(&dir)))
    } else {
        let local = env::var_os("LOCALAPPDATA").ok_or_else(|| io::Error::other("missing LOCALAPPDATA"))?;
        (PathBuf::from(local).join("rustyfiles-addons").join("rfglide"), profile::instance_name_for(None))
    };
    let parent = exe.parent().and_then(Path::parent);
    let managed = parent.is_some_and(|p| profile::same_path(p, &root));
    if !managed && parent.is_some_and(|p| p.join("installed.json").is_file()) {
        return Err(io::Error::other("Glide belongs to another store profile"));
    }
    if managed {
        check_selection(&root, version, &exe)?;
    }

    let name = HSTRING::from(format!("{instance}one"));
    let mutex = unsafe { CreateMutexW(None, false, &name)? };
    let running = unsafe { GetLastError() == ERROR_ALREADY_EXISTS };
    let mutex = unsafe { OwnedHandle::from_raw_handle(mutex.0) };
    let old = root.join("1.6.2").join(EXE);
    if running {
        if !managed {
            return Err(io::Error::other("manual build cannot replace an active Glide"));
        }
        let name = HSTRING::from(format!("{instance}exit"));
        let exit = unsafe { OwnedHandle::from_raw_handle(OpenEventW(EVENT_MODIFY_STATE, false, &name)?.0) };
        let process = previous_process(&old)?;
        let handle = HANDLE(process.as_raw_handle());
        check_entry(&root.join("1.6.2"))?;
        check_entry(&old)?;
        check_selection(&root, version, &exe)?;
        unsafe {
            if WaitForSingleObject(handle, 0) != WAIT_TIMEOUT {
                return Err(io::Error::other("Glide 1.6.2 already exiting"));
            }
            SetEvent(HANDLE(exit.as_raw_handle()))?;
            if WaitForSingleObject(handle, 5000) != WAIT_OBJECT_0 {
                return Err(io::Error::other("Glide 1.6.2 did not exit cleanly"));
            }
        }
        check_selection(&root, version, &exe)?;
    }
    Ok(Some(Handoff {
        _instance: mutex,
        startup_source: (managed && isolated.is_none()).then_some(old),
    }))
}
