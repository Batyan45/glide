//! One copy of the add-on at a time is picked by the instance mutex (`instance`); the named pipe lets commands (`--send`)
//! talk to that copy and get a reply line: toggle gestures, run a step, ask for the HUD, set start with Windows, quit.
//!
//! The pipe name carries the session number and, for an isolated profile, its hash, so two people signed in at once or two
//! test profiles never talk to each other's add-on.

use windows::core::PCWSTR;
use windows::Win32::Foundation::{CloseHandle, ERROR_PIPE_CONNECTED, INVALID_HANDLE_VALUE};
use windows::Win32::Storage::FileSystem::{PIPE_ACCESS_DUPLEX, FlushFileBuffers};
use windows::Win32::System::Pipes::{ConnectNamedPipe, CreateNamedPipeW, DisconnectNamedPipe, PIPE_READMODE_BYTE, PIPE_TYPE_BYTE, PIPE_WAIT};
use windows::Win32::System::RemoteDesktop::ProcessIdToSessionId;
use windows::Win32::System::Threading::GetCurrentProcessId;

fn wide(text: &str) -> Vec<u16> {
    text.encode_utf16().chain(std::iter::once(0)).collect()
}

fn session_id() -> u32 {
    let mut id = 0u32;
    let ok = unsafe { ProcessIdToSessionId(GetCurrentProcessId(), &mut id) }.is_ok();
    if ok { id } else { 0 }
}

pub fn pipe_name() -> String {
    crate::profile::pipe_name(session_id())
}

/// Sends one command line to the running copy and gives back its reply line. `Err` when no copy is listening (or it did not answer).
pub fn send(command: &str) -> Result<String, String> {
    use windows::Win32::Foundation::{GENERIC_READ, GENERIC_WRITE};
    use windows::Win32::Storage::FileSystem::{CreateFileW, FILE_ATTRIBUTE_NORMAL, FILE_SHARE_READ, FILE_SHARE_WRITE, OPEN_EXISTING, ReadFile, WriteFile};
    let name = wide(&pipe_name());
    let mut input = command.trim().as_bytes().to_vec();
    input.push(b'\n');
    let mut last = String::new();
    for attempt in 0..25 {
        let handle = unsafe {
            CreateFileW(PCWSTR(name.as_ptr()), (GENERIC_READ | GENERIC_WRITE).0, FILE_SHARE_READ | FILE_SHARE_WRITE, None, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, None)
        };
        match handle {
            Ok(pipe) => {
                let result = (|| -> Result<String, String> {
                    let mut written = 0u32;
                    let _ = unsafe { WriteFile(pipe, Some(&input), Some(&mut written), None) }.map_err(|e| e.to_string())?;
                    let mut output = [0u8; 1024];
                    let mut read = 0u32;
                    let _ = unsafe { ReadFile(pipe, Some(&mut output), Some(&mut read), None) }.map_err(|e| e.to_string())?;
                    Ok(String::from_utf8_lossy(&output[..(read as usize).min(output.len())]).trim().to_string())
                })();
                let _ = unsafe { CloseHandle(pipe) };
                return result;
            }
            Err(e) => {
                // (the single pipe instance may be busy with another command for a moment)
                last = e.to_string();
                if attempt < 24 {
                    std::thread::sleep(std::time::Duration::from_millis(60));
                }
            }
        }
    }
    Err(format!("no running copy answered ({last})"))
}

/// Serves commands for the life of the process on a thread of its own. `handler` gets one line and returns the reply line.
pub fn serve(handler: impl Fn(&str) -> String + Send + 'static) {
    let spawned = std::thread::Builder::new().name("rfglide-pipe".into()).spawn(move || {
        let name = wide(&pipe_name());
        let handle = unsafe {
            CreateNamedPipeW(
                PCWSTR(name.as_ptr()),
                PIPE_ACCESS_DUPLEX,
                PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT,
                1,
                4096,
                4096,
                0,
                None,
            )
        };
        if handle == INVALID_HANDLE_VALUE || handle.0.is_null() {
            crate::note!("pipe: could not create {}: {}", pipe_name(), std::io::Error::last_os_error());
            return;
        }
        loop {
            let connected = unsafe { ConnectNamedPipe(handle, None) };
            if let Err(e) = connected {
                // (ERROR_PIPE_CONNECTED: the client connected between the create and the call, which is fine)
                if e.code().0 as u32 & 0xFFFF != ERROR_PIPE_CONNECTED.0 {
                    crate::note!("pipe: ConnectNamedPipe failed: {e}");
                    std::thread::sleep(std::time::Duration::from_millis(50));
                    continue;
                }
            }
            let mut line = Vec::new();
            let mut buf = [0u8; 256];
            loop {
                let mut got = 0u32;
                let ok = unsafe { windows::Win32::Storage::FileSystem::ReadFile(handle, Some(&mut buf), Some(&mut got), None) };
                if ok.is_err() || got == 0 {
                    break;
                }
                line.extend_from_slice(&buf[..got as usize]);
                if line.contains(&b'\n') || line.len() >= 512 {
                    break;
                }
            }
            let text = String::from_utf8_lossy(&line);
            let command = text.trim();
            if command.is_empty() {
                let _ = unsafe { DisconnectNamedPipe(handle) };
                continue;
            }
            let reply = handler(command);
            let mut out = reply.into_bytes();
            out.push(b'\n');
            let mut written = 0u32;
            let _ = unsafe { windows::Win32::Storage::FileSystem::WriteFile(handle, Some(&out), Some(&mut written), None) };
            let _ = unsafe { FlushFileBuffers(handle) };
            let _ = unsafe { DisconnectNamedPipe(handle) };
        }
    });
    if let Err(e) = spawned {
        crate::note!("pipe: server thread did not start: {e}");
    }
}
