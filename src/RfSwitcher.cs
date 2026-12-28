using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace RustyGestures
{
    // Verify the preview PID as well as the window marker shared by the dock.
    internal sealed partial class RfSwitcher : IDisposable
    {
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool PostMessageW(IntPtr hwnd,uint message,IntPtr vk,IntPtr flags);
        [DllImport("user32.dll")]
        static extern uint MapVirtualKeyW(uint code,uint kind);
        [StructLayout(LayoutKind.Sequential)]
        struct LastInput { public uint Size, Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput input);
        readonly Timer timer = new Timer { Interval=16 };
        readonly Stopwatch age = new Stopwatch();
        readonly Action<string> report;
        readonly Config config;
        Process child;
        PanelGrid grid;
        AppWindow retry;
        LastInput input = new LastInput { Size=8 };
        long sentAt;
        IntPtr previous, target;
        long focusedAt;
        bool choosing, closing, untracked;
        Keys pending;
        string desk;

        public RfSwitcher(Action<string> report,Config config)
        {
            this.report=report;
            this.config=config;
            timer.Tick+=delegate { Poll(); };
        }

        public bool Ready { get { return target!=IntPtr.Zero && !closing && pending==Keys.None && age.ElapsedMilliseconds-focusedAt>=45; } }
        public bool Running { get { return child!=null && !child.HasExited; } }

        public bool NavigationReady()
        {
            // Poll from input reports too, since the timer may run late.
            if(target==IntPtr.Zero && timer.Enabled && pending==Keys.None) Poll();
            return Ready;
        }

        public static bool Matches(IntPtr hwnd,int childId)
        {
            if(hwnd==IntPtr.Zero || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return false;
            int pid;
            if(Native.GetWindowThreadProcessId(hwnd,out pid)==0 || pid!=childId ||
                Native.GetProp(hwnd,"rustyfiles.shell-window")==IntPtr.Zero) return false;
            var cls=new StringBuilder(64);
            return Native.GetClassName(hwnd,cls,cls.Capacity)>0 && cls.ToString()=="GPUI::Window";
        }

        bool Active()
        {
            return Running && target!=IntPtr.Zero &&
                Native.GetForegroundWindow()==target && Matches(target,child.Id);
        }

        bool Post(Keys key)
        {
            if(!Active()) return false;
            int flags=1 | ((int)MapVirtualKeyW((uint)key,0)<<16);
            if(key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down) flags |= 1<<24;
            else if(key!=Keys.Enter && key!=Keys.Escape) return false;
            var vk=new IntPtr((int)key);
            if(!PostMessageW(target,0x100,vk,new IntPtr(flags))) return false;
            // If the panel closed on key-down, never send key-up elsewhere.
            if (Matches(target,child.Id))
                PostMessageW(target,0x101,vk,new IntPtr(unchecked(flags | (int)0xC0000000)));
            return true;
        }

        public void Begin(int direction)
        {
            retry=null;
            if(Running)
            {
                if (closing || pending!=Keys.None || (target!=IntPtr.Zero && !Active()))
                    throw new InvalidOperationException(L.T("Дождитесь закрытия переключателя.","Wait for the switcher to close."));
                if(direction!=0 && Ready) Move(direction,0);
                choosing=direction!=0;
                return;
            }
            Drop();
            string exe=Actions.RfPath;
            if(!File.Exists(exe)) throw new FileNotFoundException(L.T("Не найден rustyfiles.exe","rustyfiles.exe not found"));
            previous=Native.GetForegroundWindow();
            desk=Native.CurrentDesktop();
            child=PanelStart.Launch(exe,config.PanelGlass);
            // Both directions start on rustyfiles' MRU card. Never wrap to the last app on open.
            choosing=direction!=0;
            age.Restart();
            timer.Start();
        }

        public void Move(int dx,int dy)
        {
            if(!Ready || !Active() || desk!=Native.CurrentDesktop()) return;
            if(grid==null) grid=PanelGrid.Read(target,previous);
            if(grid==null)
            {
                if(dx==0) return;
                // An untracked arrow makes the initial card unsafe to retry.
                untracked=true;
            }
            else if(!grid.Move(dx,dy)) return;
            if(!Post(dx!=0 ? (dx<0 ? Keys.Left : Keys.Right) : (dy<0 ? Keys.Up : Keys.Down)))
            {
                Drop();
                return;
            }
            choosing=true;
        }

        public void Finish(bool cancel)
        {
            if(cancel) retry=null;
            if(child==null || closing || (pending!=Keys.None && !cancel)) return;
            if(!cancel && !choosing) return; // Swipe up alone leaves the panel open.
            bool ready=Ready;
            pending=cancel ? Keys.Escape : Keys.Enter;
            if(ready) Poll();
            else timer.Start();
        }

        AppWindow Selected()
        {
            if(grid==null) grid=PanelGrid.Read(target,previous);
            if(grid==null) return null;
            return Candidate(grid,AppWindow.List(previous),Native.GetAncestor(previous,3));
        }

        internal static AppWindow Candidate(PanelGrid selection,System.Collections.Generic.List<AppWindow> items,IntPtr origin)
        {
            if(items.Count!=selection.Count) return null;
            var choice=items[selection.Index];
            return choice.Handle==origin?null:choice;
        }

        void CheckCommit()
        {
            // In 1.3.5 activation runs asynchronously. Even a successful switch can log a flash.
            long elapsed=age.ElapsedMilliseconds-sentAt;
            IntPtr front=Native.GetForegroundWindow();
            if(retry==null || elapsed>350 || (front!=IntPtr.Zero && front!=target && front!=previous))
            {
                Drop();
                return;
            }
            if(front!=previous || elapsed<35 || Running) return;
            var choice=retry;
            Drop();
            uint atRelease=input.Time;
            if(GetLastInputInfo(ref input) && input.Time==atRelease &&
                desk==Native.CurrentDesktop() && Native.GetForegroundWindow()==previous) choice.Focus();
        }

        void Poll()
        {
            try
            {
                if(closing) { CheckCommit(); return; }
                if(!Running) { Drop(); return; }
                if(target==IntPtr.Zero)
                {
                    IntPtr f=Native.GetForegroundWindow();
                    if(age.ElapsedMilliseconds>3500)
                    {
                        Drop();
                        report(L.T("Нет фокуса панели rustyfiles. Выберите окно вручную.","rustyfiles panel not focused. Select manually."));
                        return;
                    }
                    if(!Matches(f,child.Id))
                    {
                        int pid;
                        if(f!=IntPtr.Zero && f!=previous && Native.GetWindowThreadProcessId(f,out pid)!=0 && pid!=child.Id)
                            Finish(true);
                        return;
                    }
                    target=f;
                    focusedAt=age.ElapsedMilliseconds;
                    return; // Give GPUI time to install its focus and key handlers.
                }
                if(!Active()) { Drop(); return; }
                if(age.ElapsedMilliseconds-focusedAt<45) return;
                timer.Stop();
                if(pending==Keys.None) return;
                if(desk!=Native.CurrentDesktop()) { Drop(); return; }
                if(pending==Keys.Enter && !untracked && GetLastInputInfo(ref input)) retry=Selected();
                closing=Post(pending);
                if(closing && retry!=null)
                {
                    sentAt=age.ElapsedMilliseconds;
                    timer.Start();
                }
                pending=Keys.None;
                if(!closing) report(L.T("Переключатель недоступен.","Switcher unavailable."));
            }
            catch(Exception e) { Drop(); report(e.Message); }
        }

        void Drop()
        {
            timer.Stop();
            grid=null;
            retry=null;
            pending=Keys.None;
            if(child!=null) child.Dispose();
            child=null;
            target=IntPtr.Zero;
            choosing=closing=untracked=false;
        }

        public void Dispose()
        {
            if(!closing && Active()) Post(Keys.Escape);
            Drop();
            timer.Dispose();
        }
    }
}
