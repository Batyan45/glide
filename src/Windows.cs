using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RustyGestures
{
    internal static class Native
    {
        internal delegate bool Visitor(IntPtr window, IntPtr state);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(Visitor visit, IntPtr state);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsHungAppWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool AttachThreadInput(uint thread, uint other, bool attach);
        [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] internal static extern void SwitchToThisWindow(IntPtr hwnd, bool altTab);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr hwnd);
        [StructLayout(LayoutKind.Sequential)] internal struct Bounds { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
        [DllImport("user32.dll")] internal static extern int GetWindowLongW(IntPtr hwnd, int index);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd, int flag);
        [DllImport("user32.dll")] internal static extern IntPtr GetLastActivePopup(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr GetProp(IntPtr hwnd, string key);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetClassName(IntPtr hwnd, StringBuilder text, int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindow(string cls, string title);
        [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr hwnd, int key, out int value, int size);
        [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int key, ref int value, int size);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, Input[] data, int size);
        [StructLayout(LayoutKind.Explicit, Size=40)]
        struct Input
        {
            [FieldOffset(0)] public uint Kind;
            [FieldOffset(8)] public ushort VK;
            [FieldOffset(12)] public uint Flags;
        }

        internal static bool Chord(params Keys[] keys)
        {
            // Never borrow or release modifiers held by the user.
            foreach (int k in new int[] {16,17,18,91,92}) if (GetAsyncKeyState(k) < 0) return false;
            int n = keys.Length;
            Input[] seq = new Input[2*n];
            for (int i = 0; i < n; i++)
            {
                int code = (int)keys[i];
                if (GetAsyncKeyState(code) < 0) return false;
                uint flag = code == 91 || (code >= 33 && code <= 46) || code >= 166 ? 1u : 0;
                seq[i] = new Input { Kind=1, VK=(ushort)code, Flags=flag };
                seq[2*n-1-i] = new Input { Kind=1, VK=(ushort)code, Flags=flag|2 };
            }
            int size = Marshal.SizeOf(typeof(Input));
            int sent = (int)SendInput((uint)seq.Length, seq, size);
            if (sent == seq.Length) return true;
            int held = Math.Min(sent, seq.Length - sent);
            if (held > 0) SendInput((uint)held, seq.Skip(seq.Length-held).ToArray(), size);
            return false;
        }

        internal static string CurrentDesktop()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops"))
                {
                    var id = key == null ? null : key.GetValue("CurrentVirtualDesktop") as byte[];
                    if (id != null && id.Length == 16) return new Guid(id).ToString();
                }
            }
            catch (Exception) { }
            return "";
        }

        internal static bool SlideVisible()
        {
            return IsWindowVisible(FindWindow("VirtualDesktopHotkeySwitcher", null));
        }

        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder name,ref int length);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        internal static string Owner(IntPtr window)
        {
            int pid;
            GetWindowThreadProcessId(window, out pid);
            if (pid <= 0) return "";
            var handle=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if(handle==IntPtr.Zero) return "";
            try
            {
                var path=new StringBuilder(1024);
                int size=path.Capacity;
                return QueryFullProcessImageName(handle,0,path,ref size) ?
                    System.IO.Path.GetFileNameWithoutExtension(path.ToString()).ToLowerInvariant() : "";
            }
            finally { CloseHandle(handle); }
        }

        internal static bool TouchRunning()
        {
            // Touch v0.2: only the gesture agent owns this mutex, not its settings window.
            System.Threading.Mutex mutex;
            try
            {
                if(!System.Threading.Mutex.TryOpenExisting(@"Local\Touch.Agent.v1",
                        System.Security.AccessControl.MutexRights.Synchronize,out mutex)) return false;
                mutex.Dispose();
                return true;
            }
            catch(UnauthorizedAccessException) { return true; }
        }

        internal static bool Running(string process)
        {
            var group = Process.GetProcessesByName(process);
            try { return group.Any(p => p.SessionId == Session); }
            catch (Exception) { return false; }
            finally { foreach (var p in group) p.Dispose(); }
        }
        static readonly int Session = Process.GetCurrentProcess().SessionId;

        internal static bool IsRfShell()
        {
            if (Owner(GetShellWindow()) == "explorer") return false;
            string owner = Owner(FindWindow("Shell_TrayWnd", null));
            return owner == "rustyfiles" || (owner != "explorer" && Running("rustyfiles-shellguard") && Running("rustyfiles"));
        }
    }

    internal sealed class AppWindow
    {
        public IntPtr Handle;
        public string Title;
        public int Pid;
        public uint Thread;
        public bool CanMinimize, Maximized;
        static readonly HashSet<string> shell = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "WorkerW","Progman","Shell_TrayWnd","Shell_SecondaryTrayWnd","Windows.UI.Core.CoreWindow",
            "ApplicationManager_ImmersiveShellWindow","VirtualDesktopHotkeySwitcher",
            "MultitaskingViewFrame","XamlExplorerHostIslandWindow","TaskListThumbnailWnd",
            "Shell_InputSwitchTopLevelWindow","NotifyIconOverflowWindow","tooltips_class32"
        };

        static bool Visible(IntPtr h)
        {
            int cloaked;
            return Native.IsWindowVisible(h) && Native.GetProp(h, "rustyfiles.shell-window") == IntPtr.Zero &&
                (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) != 0 || cloaked == 0);
        }
        public bool Valid()
        {
            int pid;
            return Native.GetWindowThreadProcessId(Handle, out pid) == Thread && Pid == pid && Visible(Handle);
        }

        internal static AppWindow Read(IntPtr h)
        {
            if (!Visible(h)) return null;
            int ex = Native.GetWindowLongW(h, -20);
            bool app = (ex & 0x40000) != 0;
            if ((ex & 0x08000000) != 0 || (!app && ((ex & 0x80) != 0 || Native.GetWindow(h, 4) != IntPtr.Zero))) return null;
            Native.Bounds bounds;
            if (!Native.IsIconic(h) && Native.GetWindowRect(h,out bounds) && bounds.Right-bounds.Left<=8 && bounds.Bottom-bounds.Top<=8) return null;
            StringBuilder text = new StringBuilder(512);
            Native.GetClassName(h, text, text.Capacity);
            if (shell.Contains(text.ToString())) return null;
            if (Native.GetWindowText(h, text, text.Capacity) <= 0 && !app) return null;
            AppWindow w = new AppWindow { Handle=h, Title=text.ToString() };
            w.Thread = Native.GetWindowThreadProcessId(h, out w.Pid);
            if (w.Thread == 0) return null;
            w.CanMinimize = (Native.GetWindowLongW(h, -16) & 0x20000) != 0;
            w.Maximized = Native.IsZoomed(h);
            return w;
        }

        // A quick flick needs only the first eligible window behind the current one.
        public static AppWindow Other(IntPtr origin)
        {
            IntPtr current=Native.GetAncestor(origin,3);
            AppWindow other=null;
            Native.EnumWindows(delegate(IntPtr h, IntPtr arg) {
                if (h!=current && h!=origin) other=Read(h);
                return other==null;
            },IntPtr.Zero);
            return other;
        }

        public static List<AppWindow> List(IntPtr? previewOrigin=null)
        {
            var list = new List<AppWindow>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr arg) {
                var w = Read(h);
                if (w != null) list.Add(w);
                return true;
            }, IntPtr.Zero);
            // A fresh rustyfiles preview puts unvisited topmost windows last.
            if(previewOrigin.HasValue) list=list.OrderBy(w=>(Native.GetWindowLongW(w.Handle,-20)&8)!=0).ToList();
            IntPtr front = Native.GetAncestor(previewOrigin ?? Native.GetForegroundWindow(), 3);
            int i = list.FindIndex(w => w.Handle == front);
            if (i > 0) { AppWindow w = list[i]; list.RemoveAt(i); list.Insert(0,w); }
            return list;
        }

        public bool Down() { return Valid() && CanMinimize && !Native.IsIconic(Handle) && Native.ShowWindowAsync(Handle,7); }
        public bool Up() { return Valid() && Native.IsIconic(Handle) && Native.ShowWindowAsync(Handle, Maximized ? 3 : 4); }
        public void Focus()
        {
            if (!Valid()) return;
            if (Native.IsIconic(Handle)) Native.ShowWindowAsync(Handle,9);
            IntPtr target = Native.GetLastActivePopup(Handle);
            if (target == IntPtr.Zero || !Visible(target)) target = Handle;
            IntPtr previous = Native.GetForegroundWindow();
            if (Native.SetForegroundWindow(target) || Native.GetForegroundWindow()!=previous) return;
            // Match the quiet activation path in rustyfiles without sending a global Alt key.
            int pid;
            uint front=Native.GetWindowThreadProcessId(previous,out pid), mine=Native.GetCurrentThreadId();
            if (front!=0 && front!=mine && !Native.IsHungAppWindow(target) &&
                !Native.IsHungAppWindow(previous) && Native.AttachThreadInput(mine,front,true))
            {
                try
                {
                    if (Native.GetForegroundWindow()!=previous) return;
                    Native.BringWindowToTop(target);
                    if (Native.SetForegroundWindow(target)) return;
                }
                finally { Native.AttachThreadInput(mine,front,false); }
            }
            if (Native.GetForegroundWindow()==previous) Native.SwitchToThisWindow(target, true);
        }
    }

    // Minimize only regular application windows, keep independent snapshots across desktops.
    internal sealed class Desktop
    {
        readonly Dictionary<string,List<AppWindow>> saved = new Dictionary<string,List<AppWindow>>();
        public bool CanRestore(string id)
        {
            List<AppWindow> minimized;
            return saved.TryGetValue(id,out minimized) && minimized.Any(w=>w.Valid() && Native.IsIconic(w.Handle))
                && !AppWindow.List().Any(w=>w.CanMinimize && !Native.IsIconic(w.Handle));
        }
        public int Show(string id, IEnumerable<AppWindow> windows)
        {
            var minimized = windows.Where(w => w.Down()).ToList();
            if (minimized.Count != 0) saved[id] = minimized;
            return minimized.Count;
        }

        public bool Restore(string id, bool force, IEnumerable<AppWindow> current)
        {
            List<AppWindow> old;
            if (!saved.TryGetValue(id, out old)) return false;
            if (!force && current.Any(w => w.CanMinimize && !Native.IsIconic(w.Handle))) return false;
            saved.Remove(id);
            AppWindow first = null;
            for (int i = old.Count-1; i >= 0; --i) if (old[i].Up()) first = old[i];
            if (first == null) return false;
            var top = first;
            var wait = new Timer { Interval = 35 };
            int retries = 8;
            wait.Tick += delegate {
                if (Native.IsIconic(top.Handle) && --retries > 0) return;
                wait.Dispose();
                if (id == Native.CurrentDesktop() && !Native.IsIconic(top.Handle)) top.Focus();
            };
            wait.Start();
            return true;
        }
    }
}
