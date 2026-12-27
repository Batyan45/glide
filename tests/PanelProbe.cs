#if PANEL_PROBE
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Text;
using System.Runtime.InteropServices;

namespace RustyGestures
{
    // Opt-in integration test for a real interactive desktop. It never chooses a card.
    internal sealed partial class RfSwitcher
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Memory
        {
            public uint Size, Faults;
            public ulong PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged;
            public ulong Pagefile, PeakPagefile, PrivateBytes, PrivateWorkingSet, SharedCommit;
        }
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool K32GetProcessMemoryInfo(IntPtr process,ref Memory memory,uint size);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Native.Bounds rect);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
        [DllImport("user32.dll")] static extern IntPtr LoadCursorW(IntPtr instance,IntPtr id);
        [StructLayout(LayoutKind.Sequential)]
        struct CursorInfo { public int size, flags; public IntPtr cursor; public int x,y; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo cursor);
        static readonly IntPtr busy=LoadCursorW(IntPtr.Zero,(IntPtr)32650), wait=LoadCursorW(IntPtr.Zero,(IntPtr)32514);
        static int loading,samples,failed;

        static void WaitFor(Func<bool> done, int limit)
        {
            var t=Stopwatch.StartNew();
            while(t.ElapsedMilliseconds<limit && !done()) {
                var c=new CursorInfo{size=Marshal.SizeOf(typeof(CursorInfo))};
                if(GetCursorInfo(ref c)) { samples++; if(c.cursor==busy || c.cursor==wait) loading++; }
                else failed++;
                Application.DoEvents(); System.Threading.Thread.Sleep(8);
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            if(String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RUSTYFILES_CONFIG_DIR"))) {
                var dir=Path.Combine(Environment.CurrentDirectory,"preview-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                Environment.SetEnvironmentVariable("RUSTYFILES_CONFIG_DIR",dir);
            }
            Program.SetProcessDPIAware();
            bool rows=Array.IndexOf(args,"--rows")>=0;
            var forms=new System.Collections.Generic.List<Form>();
            try {
                if(rows) for(int i=0;i<8;i++) {
                    var f=new Form{Text="Glide test "+(i+1),StartPosition=FormStartPosition.Manual,
                        Bounds=new System.Drawing.Rectangle(-25000,-25000,320,200)};
                    forms.Add(f);
                    ShowWindow(f.Handle,4);
                }
                Application.DoEvents();
                return TestPanel(rows,Array.IndexOf(args,"--glass")>=0);
            } finally { foreach(var f in forms) f.Dispose(); }
        }
        static int TestPanel(bool rows,bool glass)
        {
            // Do not count the cursor feedback from launching the probe itself.
            System.Threading.Thread.Sleep(2200);
            using(var panel=new RfSwitcher(Console.WriteLine,new Config {PanelGlass=glass}))
            {
                var elapsed=Stopwatch.StartNew();
                panel.Begin(1);
                using(var p=Process.GetProcessById(panel.child.Id))
                {
                    WaitFor(()=>panel.Ready && panel.Active() || p.HasExited,3800);
                    if(!panel.Active())
                    {
                        Console.WriteLine("No foreground panel. Exited={0}",p.HasExited);
                        return 2;
                    }
                    Native.Bounds b; Native.GetWindowRect(panel.target,out b);
                    Console.WriteLine("Panel {0}x{1}, Glide list {2}",b.Right-b.Left,b.Bottom-b.Top,AppWindow.List().Count);
                    GetClientRect(panel.target,out b);
                    Console.WriteLine("Client {0}x{1}, DPI {2}",b.Right,b.Bottom,GetDpiForWindow(panel.target));
                    var cls=new StringBuilder(100);
                    Native.GetClassName(panel.target,cls,100);
                    Console.WriteLine("Marked foreground child: {0}, focus at ~{1} ms, ready at {2} ms, CPU {3} ms",cls,
                        elapsed.ElapsedMilliseconds-panel.age.ElapsedMilliseconds+panel.focusedAt,
                        elapsed.ElapsedMilliseconds,p.TotalProcessorTime.TotalMilliseconds);
                    var m=new Memory{Size=(uint)Marshal.SizeOf(typeof(Memory))};
                    ulong peak=0;
                    for(int i=0;i<9;i++)
                    {
                        if(!panel.Active() || !panel.Ready) return 3;
                        if(!K32GetProcessMemoryInfo(p.Handle,ref m,m.Size)) return 5;
                        peak=Math.Max(peak,m.PrivateWorkingSet);
                        if(rows && i>=1) {
                            panel.Move(0,i<=4?1:-1);
                            if(panel.grid==null) return 6;
                            Console.WriteLine("grid {0}x{1}, selected row {2}",panel.grid.Columns,panel.grid.Rows,1+panel.grid.Index/panel.grid.Columns);
                        }
                        if(!rows && (i==2 || i==5)) panel.Move(i==2?1:-1,0);
                        WaitFor(()=>false,100);
                    }
                    Console.WriteLine("Elapsed {0} ms, CPU {1} ms, max sampled private WS {2:F2} MiB, peak WS {3:F2} MiB",
                        elapsed.ElapsedMilliseconds,p.TotalProcessorTime.TotalMilliseconds,peak/1048576d,m.PeakWorkingSet/1048576d);
                    panel.Finish(true);
                    WaitFor(()=>p.HasExited,1600);
                    Console.WriteLine("Closed after Escape: "+p.HasExited);
                    Console.WriteLine("AppStarting or Wait cursor: {0} / {1} samples, failed {2}",loading,samples,failed);
                    return p.HasExited?0:4;
                }
            }
        }
    }
}
#endif
