//! C ABI for the RustyFiles add-on glass engine. Keep this module loaded for
//! the lifetime of the process. rf-glass owns a persistent rendering thread.
//! Attach the top-level HWND, put controls in child HWNDs and detach before
//! destroying the handle. An opaque, full-size child covers the entire glass.

#[cfg(not(all(windows, target_arch = "x86_64")))]
compile_error!("rfglide_glass requires 64-bit Windows on x86-64");

use rf_glass::{GlassState, LookParams};
use std::panic::catch_unwind;

#[link(name = "user32")]
unsafe extern "system" {
    fn GetWindowThreadProcessId(hwnd: isize, process: *mut u32) -> u32;
}

fn own_window(hwnd: isize) -> bool {
    let mut owner = 0;
    // SAFETY: the OS validates the opaque HWND. The output is a live u32.
    hwnd != 0
        && unsafe { GetWindowThreadProcessId(hwnd, &mut owner) } != 0
        && owner == std::process::id()
}

/// Win32 BOOL. Success means attachment was requested, not that a frame is ready.
#[unsafe(no_mangle)]
pub extern "C" fn attach(hwnd: isize, dark: i32) -> i32 {
    catch_unwind(|| i32::from(own_window(hwnd) && rf_glass::attach(hwnd, dark != 0)))
        .unwrap_or(0)
}

/// 0 off, 1 starting, 2 presented, -1 failed. On failure detach and use Acrylic.
#[unsafe(no_mangle)]
pub extern "C" fn state(hwnd: isize) -> i32 {
    catch_unwind(|| match rf_glass::state(hwnd) {
        GlassState::Off => 0,
        GlassState::Starting => 1,
        GlassState::Running => 2,
        GlassState::Failed(_) => -1,
    })
    .unwrap_or(-1)
}

/// The fifth value, surface, is the host's overlay over the glass.
#[unsafe(no_mangle)]
pub extern "C" fn set_look(frost: i32, tint: i32, refraction: i32, saturation: i32) {
    let _ = catch_unwind(|| {
        rf_glass::set_look(LookParams {
            frost: frost as f32,
            tint: tint as f32,
            refraction: refraction as f32,
            saturation: saturation as f32,
        });
    });
}

#[unsafe(no_mangle)]
pub extern "C" fn detach(hwnd: isize) {
    let _ = catch_unwind(|| {
        if hwnd != 0 && !matches!(rf_glass::state(hwnd), GlassState::Off) {
            rf_glass::detach(hwnd);
        }
    });
}
