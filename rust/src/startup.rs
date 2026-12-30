//! Start with Windows. Only the live profile owns Glide's Run value (`RustyFiles.Glide`); an isolated profile never reads or
//! writes it. The value points at this build with `--background`, and `follow_update` moves an entry that still names the
//! Glide 1.6.2 store executable over to the native build once the handoff has happened.

use std::path::{Path, PathBuf};

use windows::core::PCWSTR;
use windows::Win32::Foundation::{ERROR_FILE_NOT_FOUND, ERROR_SUCCESS};
use windows::Win32::System::Registry::{
    HKEY, HKEY_CURRENT_USER, KEY_SET_VALUE, REG_SZ, RRF_NOEXPAND, RRF_RT_REG_SZ, RegCloseKey, RegDeleteValueW, RegGetValueW, RegOpenKeyExW, RegSetValueExW,
};

use crate::profile::{self, same_path};

const RUN_KEY: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";
const VALUE_NAME: &str = "RustyFiles.Glide";

fn value_name() -> Result<Vec<u16>, String> {
    if profile::is_isolated() {
        return Err("startup is disabled in an isolated profile".into());
    }
    Ok(wide(VALUE_NAME))
}

fn wide(text: &str) -> Vec<u16> {
    text.encode_utf16().chain(std::iter::once(0)).collect()
}

fn registered_command(name: &[u16]) -> Result<Option<String>, String> {
    let sub = wide(RUN_KEY);
    let mut data = vec![0u16; 32768];
    let mut size = (data.len() * 2) as u32;
    let status = unsafe {
        RegGetValueW(HKEY_CURRENT_USER, PCWSTR(sub.as_ptr()), PCWSTR(name.as_ptr()), RRF_RT_REG_SZ | RRF_NOEXPAND, None, Some(data.as_mut_ptr().cast()), Some(&mut size))
    };
    if status == ERROR_FILE_NOT_FOUND {
        return Ok(None);
    }
    if status != ERROR_SUCCESS || size % 2 != 0 {
        return Err(format!("could not read the Run value ({})", status.0));
    }
    let units = &data[..size as usize / 2];
    String::from_utf16(units.strip_suffix(&[0]).unwrap_or(units)).map(Some).map_err(|e| e.to_string())
}

fn matches_command(command: &str, exe: &Path) -> bool {
    command.strip_prefix('"').and_then(|s| s.strip_suffix("\" --background")).is_some_and(|p| same_path(Path::new(p), exe))
}

fn owns_command(command: &str) -> bool {
    matches_command(command, &steady_exe()) || std::env::current_exe().is_ok_and(|exe| matches_command(command, &exe))
}

pub fn is_enabled() -> bool {
    value_name().and_then(|name| registered_command(&name)).is_ok_and(|cmd| cmd.is_some_and(|s| owns_command(&s)))
}

/// Use the store's stable junction only when it resolves to this build.
fn steady_exe() -> PathBuf {
    let exe = std::env::current_exe().unwrap_or_else(|_| PathBuf::from("rfglide.exe"));
    if let Some(dir) = exe.parent() {
        if dir.file_name().is_some_and(|n| n.eq_ignore_ascii_case("current")) {
            return exe;
        }
        if let (Some(addon_dir), Some(name)) = (dir.parent(), exe.file_name()) {
            let current = addon_dir.join("current").join(name);
            if let (Ok(target), Ok(actual)) = (current.canonicalize(), exe.canonicalize()) {
                if same_path(&target, &actual) {
                    return current;
                }
            }
        }
    }
    exe
}

/// Moves a Run entry that still names `old` (the 1.6.2 store executable the handoff took over from) to this build.
pub fn follow_update(old: &Path) -> Result<(), String> {
    let name = value_name()?;
    if registered_command(&name)?.is_some_and(|cmd| matches_command(&cmd, old)) {
        write_value(&name, true)?;
    }
    Ok(())
}

pub fn set_enabled(on: bool) -> Result<(), String> {
    let name = value_name()?;
    match registered_command(&name)? {
        Some(cmd) if !owns_command(&cmd) => return Err("another copy owns the Run value".into()),
        None if !on => return Ok(()),
        _ => {}
    }
    write_value(&name, on)
}

fn write_value(name: &[u16], on: bool) -> Result<(), String> {
    let sub = wide(RUN_KEY);
    let mut key = HKEY::default();
    let result = unsafe { RegOpenKeyExW(HKEY_CURRENT_USER, PCWSTR(sub.as_ptr()), Some(0), KEY_SET_VALUE, &mut key) };
    if result != ERROR_SUCCESS {
        return Err("the Run key could not be opened".into());
    }
    let result = if on {
        let data = wide(&format!("\"{}\" --background", steady_exe().display()));
        let bytes = unsafe { std::slice::from_raw_parts(data.as_ptr() as *const u8, data.len() * 2) };
        unsafe { RegSetValueExW(key, PCWSTR(name.as_ptr()), None, REG_SZ, Some(bytes)) }
    } else {
        unsafe { RegDeleteValueW(key, PCWSTR(name.as_ptr())) }
    };
    unsafe {
        let _ = RegCloseKey(key);
    }
    if result == ERROR_SUCCESS || (!on && result == ERROR_FILE_NOT_FOUND) {
        Ok(())
    } else {
        Err(format!("the Run key answered error {}", result.0))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn only_recognize_the_exact_background_command() {
        let old = Path::new(r"C:\Мой каталог\rfglide\1.6.2\rfglide.exe");
        let command = format!("\"{}\" --background", old.display());
        assert!(matches_command(&command.replace("Мой", "МОЙ"), old));
        assert!(!matches_command(r#""C:\manual\rfglide.exe" --background"#, old));
        assert!(!matches_command(&format!("{command} --settings"), old));
        assert!(!matches_command(&format!("{command}\0extra"), old));
        assert!(!matches_command("", old));
    }
}
