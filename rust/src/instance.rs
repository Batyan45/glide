//! The named events Glide already uses to talk to the running copy, and helpers for the single-instance mutex
//! (`<instance>one`) that the store handoff (`glide_162::acquire`) holds for the life of the process.
//!
//! `<instance>` is `Local\RfGlide.<guid>.` (plus the isolated profile's hash suffix), the same names Glide 1.6.x and the
//! store handoff use. A second start, or a store update, sets `open`, `test` or `exit`; this module turns those into
//! messages for the tray window. Commands with a reply still go over the named pipe.

use windows::core::PCWSTR;
use windows::Win32::Foundation::{CloseHandle, ERROR_ALREADY_EXISTS, GetLastError, HANDLE, WAIT_OBJECT_0};
use windows::Win32::System::Threading::{CreateEventW, CreateMutexW, EVENT_MODIFY_STATE, INFINITE, OpenEventW, SetEvent, WaitForMultipleObjects};

pub const OPEN: &str = "open";
pub const TEST: &str = "test";
pub const EXIT: &str = "exit";

fn wide(text: &str) -> Vec<u16> {
    text.encode_utf16().chain(std::iter::once(0)).collect()
}

fn object_name(object: &str) -> Vec<u16> {
    wide(&format!("{}{}", crate::profile::instance_name(), object))
}

/// True when no copy of this session and profile holds the mutex.
pub fn free() -> bool {
    let name = object_name("one");
    match unsafe { CreateMutexW(None, false, PCWSTR(name.as_ptr())) } {
        Ok(handle) => {
            let exists = unsafe { GetLastError() } == ERROR_ALREADY_EXISTS;
            let _ = unsafe { CloseHandle(handle) };
            !exists
        }
        Err(_) => true,
    }
}

/// Sets one of this profile's events (`open`, `test`, `exit`). True when the event existed and was set.
pub fn signal(event: &str) -> bool {
    let name = object_name(event);
    unsafe {
        match OpenEventW(EVENT_MODIFY_STATE, false, PCWSTR(name.as_ptr())) {
            Ok(handle) => {
                let ok = SetEvent(handle).is_ok();
                let _ = CloseHandle(handle);
                ok
            }
            Err(_) => false,
        }
    }
}

fn create_event(event: &str) -> Option<HANDLE> {
    let name = object_name(event);
    unsafe { CreateEventW(None, false, false, PCWSTR(name.as_ptr())) }.ok()
}

/// Waits on this profile's `exit`, `open` and `test` events and posts the matching message to the tray window.
pub fn listen() {
    let (Some(exit), Some(open), Some(test)) = (create_event(EXIT), create_event(OPEN), create_event(TEST)) else {
        crate::note!("instance: events could not be created");
        return;
    };
    // (HANDLE is not Send: carry the three handles into the thread as isize and rebuild them there, like TRAY_HWND)
    let raw = [exit.0 as isize, open.0 as isize, test.0 as isize];
    let spawned = std::thread::Builder::new().name("rfglide-instance".into()).spawn(move || {
        let handles = [HANDLE(raw[0] as *mut _), HANDLE(raw[1] as *mut _), HANDLE(raw[2] as *mut _)];
        loop {
            let hit = unsafe { WaitForMultipleObjects(&handles, false, INFINITE) };
            match hit.0.wrapping_sub(WAIT_OBJECT_0.0) {
                0 => crate::post_to_tray(crate::WM_QUIT_REQUEST),
                1 => crate::post_to_tray(crate::WM_OPEN_LAUNCHER),
                // (Test mode opens the launcher for now; Glide's panel and its test mode arrive with the switcher port)
                2 => crate::post_to_tray(crate::WM_OPEN_LAUNCHER),
                _ => break,
            }
        }
    });
    if let Err(e) = spawned {
        crate::note!("instance: listener thread did not start: {e}");
    }
}
