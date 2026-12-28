using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RustyGestures
{
    internal static class WindowTests
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateDesktop(string name, IntPtr dev, IntPtr mode, uint flags, uint access, IntPtr sa);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
        [DllImport("user32.dll", SetLastError = true)] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint id);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetUserObjectInformation(IntPtr desktop, int info, StringBuilder name, int bytes, out uint needed);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string name, IntPtr value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h, string name);
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();

        static void Check(bool condition, string note)
        {
            if (!condition) throw new InvalidOperationException("Window tests: " + note);
        }

        // All test HWNDs stay on a noninteractive desktop.
        public static void Run()
        {
            IntPtr desk = IntPtr.Zero;
            Exception failure = null;
            var thread = new Thread(delegate()
            {
                try
                {
                    string name = "RustyGesturesTests-" + Guid.NewGuid().ToString("N");
                    const uint rights = 1 | 2 | 0x40 | 0x80; // read, create window, enumerate, write objects
                    desk = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, rights, IntPtr.Zero);
                    if (desk == IntPtr.Zero || !SetThreadDesktop(desk)) throw new Win32Exception();
                    var actual = new StringBuilder(128);
                    uint needed;
                    if (!GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()), 2, actual,
                        actual.Capacity * 2, out needed)) throw new Win32Exception();
                    Check(name == actual.ToString(), "isolated desktop required");
                    Exercise(name);
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (desk != IntPtr.Zero && !CloseDesktop(desk) && failure == null) failure = new Win32Exception();
            if (failure != null) throw new InvalidOperationException("Isolated window tests failed", failure);
            Console.WriteLine("PASS WindowTests: isolated HWNDs, minimize/restore, exclusion, carousel selection and disposal.");
        }

        static void PumpUntil(Func<bool> done, string description)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 2000)
            {
                Application.DoEvents();
                if (done()) return;
                Thread.Sleep(5);
            }
            Check(false, description);
        }

        static void Exercise(string id)
        {
            var style=Look.Read(new string[0]);
            style.material="acrylic";
            var config = new Config();
            using (var settings = new Settings(config, style, SystemIcons.Application))
            {
                settings.OpenPanel();
                settings.SelectPage(0,1);
                settings.SelectPage(1,1);
                settings.SelectPage(2,1);
                var tray = settings.Controls.OfType<Panel>()
                    .SelectMany(panel => panel.Controls.OfType<CheckBox>())
                    .Single(box => box.Text == L.T("Показывать значок в трее", "Show tray icon"));
                int changes = 0;
                settings.Changed = () => changes++;
                Check(!tray.Checked && !config.ShowTrayIcon, "tray icon hidden by default");
                tray.AccessibilityObject.DoDefaultAction();
                Check(tray.Checked && config.ShowTrayIcon && changes == 1, "enable tray icon");
                tray.AccessibilityObject.DoDefaultAction();
                Check(!tray.Checked && !config.ShowTrayIcon && changes == 2, "disable tray icon");
                settings.HidePanel();
                Check(!settings.Visible, "settings hidden");
                settings.OpenPanel();
                Check(settings.Visible && !tray.Checked && !config.ShowTrayIcon, "reopen settings without a tray icon");
            }
            using (var normal = new Form { Text = "Normal" })
            using (var maximized = new Form { Text = "Maximized", WindowState = FormWindowState.Maximized })
            using (var minimized = new Form { Text = "Minimized", WindowState = FormWindowState.Minimized })
            using (var noMin = new Form { Text = "Fixed", MinimizeBox = false })
            using (var shell = new Form { Text = "Mock shell" })
            using (var hidden = new Form { Text = "Hidden" })
            using (var tool = new Form { Text = "Tool", FormBorderStyle = FormBorderStyle.FixedToolWindow, ShowInTaskbar = false })
            {
                foreach (Form f in new[] { normal, maximized, minimized, noMin, shell, tool }) f.Show();
                Application.DoEvents();
                const string marker = "rustyfiles.shell-window";
                Check(SetProp(shell.Handle, marker, new IntPtr(1)), "mark shell");
                try
                {
                    Check(AppWindow.Read(shell.Handle) == null, "shell property exclusion");
                    Check(AppWindow.Read(hidden.Handle) == null, "hidden window exclusion");
                    Check(AppWindow.Read(tool.Handle) == null, "tool exclusion");
                    var windows = new[] { normal, maximized, minimized, noMin }.Select(f => AppWindow.Read(f.Handle)).ToList();
                    Check(windows.All(w => w != null && w.Valid() && w.Thread == GetCurrentThreadId()), "own windows accepted");
                    var first=AppWindow.Other(IntPtr.Zero);
                    Check(first!=null && windows.Any(w=>w.Handle==first.Handle),"fast switch skips shell and tools");
                    var other=AppWindow.Other(first.Handle);
                    Check(other!=null && other.Handle!=first.Handle && windows.Any(w=>w.Handle==other.Handle),"fast switch skips current window");
                    noMin.TopMost=true;
                    var order=AppWindow.List(normal.Handle);
                    Check(order[0].Handle==normal.Handle && order.Last().Handle==noMin.Handle,"preview order preserves origin and defers topmost windows");
                    Check(AppWindow.List(noMin.Handle)[0].Handle==noMin.Handle,"topmost origin stays first");
                    noMin.TopMost=false;
                    Check(windows[1].Maximized && Native.IsIconic(minimized.Handle) && !windows[3].CanMinimize, "original states");
                    TestCarousel(windows);
                    var desktop = new Desktop();
                    Check(desktop.Show(id, windows) == 2, "minimize eligible windows only");
                    PumpUntil(() => Native.IsIconic(normal.Handle) && Native.IsIconic(maximized.Handle), "minimize");
                    Check(!Native.IsIconic(noMin.Handle) && !Native.IsIconic(shell.Handle), "non-minimizable and shell untouched");
                    Check(desktop.Show(id, windows) == 0, "second down preserves snapshot");
                    Check(!desktop.Restore(id + "-other", true, windows), "independent desktop IDs");
                    Check(desktop.Restore(id, false, windows), "restore snapshot");
                    PumpUntil(() => !Native.IsIconic(normal.Handle) && Native.IsZoomed(maximized.Handle), "restore previous states");
                    Check(Native.IsIconic(minimized.Handle), "pre-minimized window stays minimized");
                    Check(!desktop.Restore(id, true, windows), "snapshot consumed once");
                    Check(desktop.Show(id, windows) == 2, "new cycle");
                    PumpUntil(() => Native.IsIconic(normal.Handle) && Native.IsIconic(maximized.Handle), "second minimize");
                    Check(windows[0].Up(), "manual restore");
                    PumpUntil(() => !Native.IsIconic(normal.Handle), "manual restore completed");
                    Check(!desktop.Restore(id, false, windows), "guard against visible applications");
                    Check(desktop.Restore(id, true, windows), "explicit restore");
                    PumpUntil(() => Native.IsZoomed(maximized.Handle), "explicit restore completed");
                    Thread.Sleep(60);
                    Application.DoEvents(); // let the deferred restore timers expire
                    normal.Dispose();
                    Check(!windows[0].Valid() && !windows[0].Down(), "closed window ignored");
                }
                finally { RemoveProp(shell.Handle, marker); }
            }
        }

        static void TestCarousel(List<AppWindow> windows)
        {
            Dictionary<int, IntPtr> handles;
            using (var view = new Carousel(windows, Color.DeepSkyBlue))
            {
                IntPtr active = GetActiveWindow();
                view.Step(-1);
                Check(view.Selected == windows.Last(), "wrap left");
                view.Show();
                Application.DoEvents();
                Check(GetActiveWindow() == active, "HUD took focus (" + active + " -> " + GetActiveWindow() + ", HUD " + view.Handle + ")");
                Check(AppWindow.Read(view.Handle) == null, "HUD excluded from switcher");
                Check((Native.GetWindowLongW(view.Handle, -20) & 8) != 0, "HUD topmost");
                view.Step(1);
                Check(view.Selected == windows.First(), "wrap right");
                view.Step(windows.Count * 2 + 1);
                Check(view.Selected == windows[1], "long swipe");
                handles = (Dictionary<int, IntPtr>)typeof(Carousel).GetField("thumbnails",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(view);
                Console.WriteLine("DWM thumbnails on test desktop: " + handles.Count);
                Check(handles.Count <= windows.Count, "bounded registrations");
            }
            Check(handles.Count == 0, "all DWM thumbnails released");
        }
    }
}
