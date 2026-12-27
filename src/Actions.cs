using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RustyGestures
{
    internal sealed class Actions : IDisposable
    {
        readonly Desktop desktop = new Desktop();
        readonly Action<string> report;
        Carousel carousel;
        string before;
        readonly RfSwitcher panel;
        readonly Timer hold = new Timer();
        readonly Stopwatch stroke = new Stopwatch();
        int openAt;
        IntPtr origin;
        bool inGrid;
        int contacts;
        public int Contacts
        {
            get { return contacts; }
            set
            {
                if(hold.Enabled && value==3 && contacts<3)
                    openAt=Math.Max(openAt,(int)stroke.ElapsedMilliseconds+30);
                contacts=value;
            }
        }
        public bool GridReady { get { return inGrid && !hold.Enabled && panel.NavigationReady(); } }
        public Color Accent = Color.Turquoise;
        public static string RfPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"rustyfiles\current\rustyfiles.exe");
            }
        }

        public Actions(Action<string> report,Config config)
        {
            this.report = report;
            panel = new RfSwitcher(report,config);
            hold.Tick += delegate { OpenHeld(); };
        }
        // Raw input can arrive before the low-priority WM_TIMER message.
        public void OpenHeld()
        {
            if(Contacts!=3 || !hold.Enabled || stroke.ElapsedMilliseconds<openAt) return;
            hold.Stop();
            if(!inGrid || origin!=Native.GetForegroundWindow() || before!=Native.CurrentDesktop()) return;
            try { panel.Begin(1); }
            catch(Exception ex) { report(ex.Message); }
        }
        public void Begin()
        {
            Cancel();
            stroke.Restart();
            origin=Native.GetForegroundWindow();
            before = Native.CurrentDesktop();
        }
        public void Cancel()
        {
            hold.Stop();
            if(inGrid) { inGrid=false; panel.Finish(true); }
            if (carousel != null) { carousel.Dispose(); carousel = null; }
        }
        public void Abort()
        {
            Cancel();
            panel.Finish(true);
        }
        public void Dispose()
        {
            Cancel();
            panel.Dispose();
            hold.Dispose();
        }
        public bool EnterGrid(Gesture g,Operation op,int panelDelay)
        {
            if(g==Gesture.Left3 || g==Gesture.Right3)
            {
                if(op!=Operation.NextApp && op!=Operation.PrevApp) return false;
                bool running=panel.Running;
                if(!running && (origin!=Native.GetForegroundWindow() || before!=Native.CurrentDesktop()))
                {
                    inGrid=true;
                    return true;
                }
                // Count from touch-down so slower swipes don't pay a second delay.
                int remaining=panelDelay-(int)stroke.ElapsedMilliseconds;
                if(remaining>0 && !running)
                {
                    openAt=panelDelay;
                    hold.Interval=remaining;
                    hold.Start();
                }
                else panel.Begin(op==Operation.NextApp ? 1 : -1);
            }
            else if(g==Gesture.Up3 && (op==Operation.Overview || op==Operation.RestoreOrView))
            {
                if(op==Operation.RestoreOrView && desktop.CanRestore(before)) return false;
                panel.Begin(0);
            }
            else return false;
            inGrid=true;
            return true;
        }
        public void MoveGrid(int dx,int dy)
        {
            if(inGrid) panel.Move(dx,dy);
        }
        public void Preview(int steps)
        {
            if (steps == 0) return;
            if (carousel == null)
            {
                var items = AppWindow.List();
                if (items.Count == 0) return;
                carousel = new Carousel(items, Accent);
                // From an empty desktop the first forward step should restore the most recent app.
                if (steps > 0 && Native.IsIconic(items[0].Handle)) steps--;
            }
            carousel.Step(steps);
            if (!carousel.Visible) carousel.Show();
        }
        void Press(params Keys[] keys)
        {
            if (!Native.Chord(keys)) report(L.T("Комбинация недоступна. Отпустите клавиши.", "Shortcut unavailable. Release held keys."));
        }

        void RustyFiles(string arg)
        {
            if (!File.Exists(RfPath))
            {
                report(L.T("Не найден установленный rustyfiles.exe", "Installed rustyfiles.exe not found"));
                return;
            }
            var p = Process.Start(new ProcessStartInfo(RfPath, arg) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(RfPath) });
            if (p != null) p.Dispose();
        }

        public void Run(Operation operation)
        {
            if(inGrid)
            {
                inGrid=false;
                if(hold.Enabled)
                {
                    hold.Stop();
                    if(before!=Native.CurrentDesktop() || origin!=Native.GetForegroundWindow()) return;
                    var other=AppWindow.Other(origin);
                    if(other!=null && origin==Native.GetForegroundWindow()) other.Focus();
                    return;
                }
                panel.Finish(before!=Native.CurrentDesktop());
                return;
            }
            var selected = carousel == null ? null : carousel.Selected;
            Cancel();
            string id = Native.CurrentDesktop();
            switch (operation)
            {
                case Operation.Desktop:
                    var windows = AppWindow.List();
                    if (!desktop.Restore(id, false, windows)) desktop.Show(id, windows);
                    break;
                case Operation.Restore:
                    desktop.Restore(id, true, null);
                    break;
                case Operation.RestoreOrView:
                    if (!desktop.Restore(id, false, AppWindow.List())) panel.Begin(0);
                    break;
                case Operation.Overview: panel.Begin(0); break;
                case Operation.Search: RustyFiles("--quick-search"); break;
                case Operation.Files: RustyFiles(""); break;
                case Operation.NextApp:
                case Operation.PrevApp:
                    if (selected == null)
                    {
                        var list = AppWindow.List();
                        if (list.Count == 0) break;
                        selected = list[operation == Operation.PrevApp ? list.Count-1 : 1 % list.Count];
                    }
                    if (before == id) selected.Focus();
                    break;
                case Operation.Minimize:
                    var w = AppWindow.Read(Native.GetAncestor(Native.GetForegroundWindow(),3));
                    if (w != null) w.Down();
                    break;
                case Operation.NextDesk:
                case Operation.PrevDesk:
                    if (before==id && !Native.SlideVisible())
                        Press(Keys.LWin, Keys.LControlKey, operation==Operation.NextDesk ? Keys.Right : Keys.Left);
                    break;
                case Operation.Windows: break;
                case Operation.Notifications:
                    using (Process.Start(new ProcessStartInfo("ms-actioncenter:") { UseShellExecute = true })) {}
                    break;
                case Operation.VolumeDown: Press(Keys.VolumeDown); break;
                case Operation.VolumeUp: Press(Keys.VolumeUp); break;
                case Operation.Mute: Press(Keys.VolumeMute); break;
                case Operation.PlayPause: Press(Keys.MediaPlayPause); break;
                case Operation.Back: Press(Keys.BrowserBack); break;
                case Operation.Forward: Press(Keys.BrowserForward); break;
                case Operation.NextTab: Press(Keys.LControlKey, Keys.Tab); break;
                case Operation.PrevTab: Press(Keys.LControlKey, Keys.LShiftKey, Keys.Tab); break;
            }
        }
    }
}
