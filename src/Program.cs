using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

[assembly: AssemblyTitle("Glide for rustyfiles")]
[assembly: AssemblyDescription("Precision Touchpad gestures for the rustyfiles desktop")]
[assembly: AssemblyVersion("1.6.2.0")]
[assembly: AssemblyFileVersion("1.6.2.0")]

namespace RustyGestures
{
    internal static class Program
    {
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        const string Id = @"Local\RfGlide.65ab38b4-afa3-4150-86ae-d4543f3487cd.";
        internal static readonly string Profile = Environment.GetEnvironmentVariable("RUSTYFILES_CONFIG_DIR");
        internal static bool Isolated { get { return !String.IsNullOrWhiteSpace(Profile); } }
        [STAThread]
        static void Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            string instance=Id;
            if (Isolated)
            {
                using (var hash=System.Security.Cryptography.SHA256.Create())
                    instance+=BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(Profile).ToUpperInvariant())))+".";
            }
            if (Array.IndexOf(args,"--uninstall")<0) StoreUpdate.TakeOver(instance);
            using(var one=new Mutex(false,instance+"one",out first))
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,instance+"open"))
            using(var test=new EventWaitHandle(false,EventResetMode.AutoReset,instance+"test"))
            using(var exit=new EventWaitHandle(false,EventResetMode.AutoReset,instance+"exit"))
            {
                try
                {
                    if (Array.IndexOf(args,"--uninstall")>=0)
                    {
                        Startup.Active=false;
                        if (!first) exit.Set();
                        return;
                    }
                    if(!first)
                    {
                        if(Array.IndexOf(args,"--test")>=0) test.Set();
                        else if(Array.IndexOf(args,"--background")<0) show.Set();
                        return;
                    }
                    Startup.FollowUpdate();
                    using(var app=new Glide(args,show,test,exit)) Application.Run(app);
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Glide", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
    }

    internal sealed class Glide : ApplicationContext
    {
        readonly EventWaitHandle show,test,exit;
        readonly string[] args;
        readonly Config config;
        Settings ui;
        readonly bool startTesting;
        readonly Touchpad pad;
        readonly StoreUpdate updates=new StoreUpdate();
        readonly Actions actions;
        readonly Recognizer recognition;
        readonly Stopwatch clock=Stopwatch.StartNew();
        const int Idle=400;
        readonly Timer pump=new Timer { Interval=Idle };
        readonly NotifyIcon tray;
        readonly Icon logo;
        readonly string path=Path.Combine(Program.Isolated ? Program.Profile : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"rfglide\settings.json");
        bool touch,rf,armed,failed;
        long refreshAt, fastUntil;
        Look look;
        string hardware="";
        public Glide(string[] args, EventWaitHandle show, EventWaitHandle test, EventWaitHandle exit)
        {
            this.args=args; this.show=show; this.test=test; this.exit=exit;
            startTesting=Program.Isolated || Array.IndexOf(args,"--test")>=0;
            look=Look.Read(args);
            bool broken=false;
            try { config=Config.Read(path); }
            catch (Exception) { config=new Config { Enabled=false }; broken=true; }
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Glide.ico"))
                logo=stream==null ? Icon.ExtractAssociatedIcon(Application.ExecutablePath) : new Icon(stream,32,32);
            actions=new Actions(Report,config) { Accent=look.Accent };
            recognition=new Recognizer(config);
            recognition.Begin=Begin;
            recognition.EnterGrid=(g,op)=>CanRun && actions.EnterGrid(g,op,recognition.PanelDelay);
            recognition.GridReady=()=>actions.GridReady;
            recognition.MoveGrid=(x,y)=>{ if(CanRun) actions.MoveGrid(x,y); };
            recognition.Preview=Preview;
            recognition.Finish=Finish;
            recognition.Cancelled=Disarm;
            recognition.Superseded=actions.Cancel;
            tray=new NotifyIcon { Icon=logo, Text="Glide  ·  rustyfiles" };
            tray.DoubleClick+=delegate { OpenPanel(); };
            tray.MouseDown+=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Right && tray.ContextMenuStrip==null) BuildMenu();
            };
            pad=new Touchpad(Frame,s=> { hardware=s; Update(); });
            try { pad.Start(); }
            catch(Exception ex) { failed=true; hardware=ex.Message; }
            pump.Tick+=Tick;
            pump.Start();
            if (Array.IndexOf(args,"--background")<0 || failed || broken)
            {
                OpenPanel();
                if (broken) ui.Error=L.T("Ошибка settings.json. Жесты приостановлены.","Invalid settings.json. Gestures paused.");
            }
            Update();
        }
        bool Testing { get { return ui==null ? startTesting : ui.Testing; } }
        bool Visible { get { return ui!=null && ui.Visible && ui.WindowState!=FormWindowState.Minimized; } }
        void OpenPanel(bool testMode=false)
        {
            if (ui==null)
            {
                ui=new Settings(config,look,logo) { Testing=startTesting, Changed=Save, Quit=ExitThread, ResetGesture=Reset };
                ui.Disposed+=delegate { ui=null; };
            }
            ui.OpenPanel();
            if (testMode) ui.SetTest(true);
            Refresh();
        }
        void BuildMenu()
        {
            var menu=new ContextMenuStrip();
            menu.Items.Add(L.T("Настройки Glide","Glide settings"),null,delegate { OpenPanel(); });
            menu.Items.Add(config.Enabled?L.T("Приостановить","Pause"):L.T("Включить","Enable"),null,
                delegate { config.Enabled=!config.Enabled; Save(); });
            menu.Items.Add(L.T("Проверить жесты","Test gestures"),null,delegate { OpenPanel(true); });
            menu.Items.Add(L.T("Выйти","Quit"),null,delegate { ExitThread(); });
            tray.ContextMenuStrip=menu;
            menu.Opening+=delegate {
                menu.Items[1].Text=config.Enabled?L.T("Приостановить","Pause"):L.T("Включить","Enable");
            };
        }
        void Report(string msg)
        {
            if (!Visible) return;
            ui.EventText=msg;
            Update();
        }
        bool Allowed { get { return config.Enabled && (!config.OnlyShell || rf) && (!config.PauseForTouch || !touch); } }
        bool CanRun { get { return armed && Allowed && !Testing; } }
        void Disarm() { armed=false; actions.Cancel(); }
        void Reset()
        {
            recognition.Reset();
            armed=false;
            actions.Abort();
            actions.Contacts=0;
            pump.Interval=Idle;
            Update();
        }
        void Save()
        {
            Reset();
            try { config.Save(path); if (ui!=null) ui.Error=""; }
            catch (Exception ex) { if (!Visible) OpenPanel(); ui.Error=L.T("Не удалось сохранить. ","Save failed. ")+ex.Message; }
            Update();
        }
        bool Refresh(bool gesture=false)
        {
            if(!gesture) refreshAt=clock.ElapsedMilliseconds+2000;
            bool wasAllowed=Allowed;
            bool ready=false;
            try
            {
                if (!gesture && look.Changed)
                {
                    look=Look.Read(args);
                    if(ui!=null) ui.Reload(look);
                    actions.Accent=look.Accent;
                    if(tray.ContextMenuStrip!=null) { tray.ContextMenuStrip.Dispose(); tray.ContextMenuStrip=null; }
                }
                rf=Native.IsRfShell();
                touch=config.PauseForTouch && Native.TouchRunning();
                ready=Allowed;
            }
            catch (Exception ex) { rf=false; if (Visible) ui.Error=ex.Message; }
            if (!ready) { armed=false; actions.Abort(); }
            if(!gesture || wasAllowed!=ready || !ready) Update();
            return ready;
        }

        void Update()
        {
            tray.Text=Testing ? L.T("Glide  ·  тестовый режим","Glide  ·  test mode") :
                Allowed || (refreshAt==0 && config.Enabled) ? "Glide  ·  rustyfiles" : L.T("Glide  ·  пауза","Glide  ·  paused");
            tray.Visible=config.ShowTrayIcon;
            if (!Visible) return;
            ui.Status = failed? L.T("Ошибка Raw Input","Raw Input error") :
                ui.Testing? L.T("Тест  ·  действия Glide отключены","Test mode  ·  Glide actions disabled") :
                !config.Enabled? L.T("Распознавание приостановлено","Recognition paused") :
                config.PauseForTouch && touch? L.T("Пауза  ·  закройте Touch для продолжения","Paused  ·  quit Touch to resume") :
                config.OnlyShell && !rf? L.T("Ожидание оболочки rustyfiles","Waiting for the rustyfiles shell") :
                rf? L.T("Оболочка rustyfiles  ·  активно","rustyfiles shell  ·  active"):L.T("Активно во всех оболочках","Active in all shells");
            var info=L.Device(hardware);
            ui.DeviceText=info + (ui.Testing ? L.T("    /    Пальцев на панели   ","    /    Fingers down   ")+Math.Max(0,actions.Contacts) : "");
            ui.UpdateLabels();
        }
        void Begin()
        {
            armed=false;
            if(Testing) return;
            actions.Begin();
            armed=Refresh(true);
        }
        void Preview(Gesture g, Operation op, int steps)
        {
            if (CanRun) actions.Preview(steps);
            if (Visible) Report(L.GestureName(g)+"    →    "+L.Action(op));
        }
        void Finish(Gesture g,Operation op)
        {
            bool execute=CanRun;
            armed=false;
            if (Visible && (Testing || execute)) Report(L.GestureName(g)+"    →    "+L.Action(op));
            if (execute && op!=Operation.Windows) actions.Run(op);
            else if (Allowed) actions.Cancel();
            else actions.Abort();
        }
        void Frame(int n,double x,double y)
        {
            // Recheck shell ownership at the start of each stroke.
            if (!Testing && !config.Enabled) return;
            try
            {
                long now=clock.ElapsedMilliseconds;
                if (n>=3) { fastUntil=now+700; pump.Interval=100; }
                if (actions.Contacts!=n) { actions.Contacts=n; if(Testing && Visible) Update(); }
                recognition.Frame(n,x,y,now);
                if(n==3 && CanRun) actions.OpenHeld();
            }
            catch (Exception ex)
            {
                Reset();
                if(n>0) recognition.Frame(-1,0,0,clock.ElapsedMilliseconds);
                Report(ex.Message);
            }
        }
        void Tick(object sender,EventArgs e)
        {
            if(exit.WaitOne(0)) { ExitThread(); return; }
            if(test.WaitOne(0)) OpenPanel(true);
            if(show.WaitOne(0)) OpenPanel();
            long now=clock.ElapsedMilliseconds;
            recognition.Expire(now);
            if(Visible) ui.CheckGlass();
            else if(ui!=null && !ui.Visible && !ui.Testing && !startTesting)
                ui.Dispose();
            if(now>=fastUntil) pump.Interval=Idle;
            if(now>=refreshAt)
            {
                if(now>=fastUntil && actions.Contacts==0) updates.Check(Visible);
                if(Visible || look.Changed) Refresh();
                else refreshAt=now+2000;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                pump.Dispose(); updates.Dispose(); pad.Dispose(); actions.Dispose();
                tray.Visible=false;
                if(tray.ContextMenuStrip!=null) tray.ContextMenuStrip.Dispose();
                tray.Dispose();
                if(ui!=null) { ui.ClosingApp=true; ui.Dispose(); }
                logo.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
