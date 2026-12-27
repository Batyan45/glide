using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RustyGestures
{
    internal static class PanelStart
    {
        // Keep preview settings separate from the shell profile.
        internal static readonly string Profile = Path.Combine(Program.Isolated ? Program.Profile :
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"rfglide\panel");
        const uint STARTF_FORCEOFFFEEDBACK = 0x80, CREATE_UNICODE_ENVIRONMENT = 0x400;

        [StructLayout(LayoutKind.Sequential)]
        struct StartupInfo
        {
            public uint Size;
            public IntPtr Reserved, Desktop, Title;
            public uint X, Y, Width, Height, Columns, Rows, Fill, Flags;
            public ushort Show, ReservedSize;
            public IntPtr ReservedData, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ProcessInfo
        {
            public IntPtr Process, Thread;
            public int ProcessId, ThreadId;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern bool CreateProcessW(string app, StringBuilder command, IntPtr processAttr, IntPtr threadAttr,
            bool inheritHandles, uint flags, byte[] environment, string directory, ref StartupInfo startup, out ProcessInfo info);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        internal static Process Launch(string exe,bool glass)
        {
            if (!Path.IsPathRooted(exe) || !string.Equals(Path.GetFileName(exe), "rustyfiles.exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Expected the full path to rustyfiles.exe", "exe");
            exe = Path.GetFullPath(exe);
            var vars = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry item in Environment.GetEnvironmentVariables())
                vars[(string)item.Key] = (string)item.Value;
            Directory.CreateDirectory(Profile);
            string settings=Path.Combine(Profile,"settings.toml");
            if(!File.Exists(settings))
            {
                using(var f=new FileStream(settings,FileMode.CreateNew,FileAccess.Write))
                using(var text=new StreamWriter(f))
                    text.WriteLine("hide_tray_icon = true\ndirectlook_enabled = false");
            }
            vars["RUSTYFILES_CONFIG_DIR"] = Profile;
            vars["RUSTYFILES_INSTANCE"] = vars["RUSTYFILES_LOOK_INSTANCE"] = "rfglide-panel";
            vars["RUSTYFILES_MULTI_INSTANCE"]="1";
            vars["RUSTYFILES_NO_DOCK"] = vars["RUSTYFILES_NO_INDEX"] = "1";
            // Apply these flags only to the preview process.
            vars["RUSTYFILES_FAST_START"]="1";
            if(!glass) vars["RUSTYFILES_NO_BACKDROP"]="1";
            vars["RUST_LOG"] = "rf_app::shell::switcher=info";
            var block = new StringBuilder();
            foreach (var pair in vars) block.Append(pair.Key).Append('=').Append(pair.Value).Append('\0');
            byte[] environment = Encoding.Unicode.GetBytes(block.Append('\0').ToString());
            var command = new StringBuilder("\"" + exe + "\" --switcher-preview");
            var startup = new StartupInfo { Size = (uint)Marshal.SizeOf(typeof(StartupInfo)), Flags = STARTF_FORCEOFFFEEDBACK };
            ProcessInfo info;
            if (!CreateProcessW(exe, command, IntPtr.Zero, IntPtr.Zero, false, CREATE_UNICODE_ENVIRONMENT,
                environment, Path.GetDirectoryName(exe), ref startup, out info))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var child = Process.GetProcessById(info.ProcessId);
                // Acquire a managed handle before releasing the original, so the PID cannot be reused.
                try { var handle = child.Handle; return child; }
                catch { child.Dispose(); throw; }
            }
            finally
            {
                CloseHandle(info.Thread);
                CloseHandle(info.Process);
            }
        }
    }
}
