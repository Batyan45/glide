using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace RustyGestures
{
    internal static class Startup
    {
        const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run", Value = "RustyFiles.Glide";
        static string Command { get { return "\"" + Application.ExecutablePath + "\" --background"; } }
        // Recognise only a versioned sibling installed by the same add-on manager.
        static bool Owned(string command)
        {
            if(String.Equals(command,Command,StringComparison.OrdinalIgnoreCase)) return true;
            const string tail="\" --background";
            if(command==null || !command.StartsWith("\"") || !command.EndsWith(tail) || command.Length<=tail.Length+1) return false;
            var file=new System.IO.FileInfo(command.Substring(1,command.Length-tail.Length-1));
            var folder=new System.IO.FileInfo(Application.ExecutablePath).Directory.Parent;
            Version version;
            return folder!=null && folder.Name=="rfglide" && file.Name=="rfglide.exe" &&
                file.Directory.Parent!=null && String.Equals(file.Directory.Parent.FullName,folder.FullName,StringComparison.OrdinalIgnoreCase) &&
                Version.TryParse(file.Directory.Name,out version);
        }
        public static void FollowUpdate()
        {
            if(Program.Isolated) return;
            try
            {
                using(var key=Registry.CurrentUser.OpenSubKey(Path))
                {
                    string old=key==null?null:key.GetValue(Value) as string;
                    if(old!=Command && Owned(old)) Active=true;
                }
            }
            catch(Exception) { } // A failed optional Run migration must not disable gestures.
        }
        internal static bool Active
        {
            get
            {
                if(Program.Isolated) return false;
                try { using (var key = Registry.CurrentUser.OpenSubKey(Path)) return key != null && Owned(key.GetValue(Value) as string); }
                catch (Exception) { return false; }
            }
            set
            {
                if(Program.Isolated) return;
                if (value) { using (var key = Registry.CurrentUser.CreateSubKey(Path)) key.SetValue(Value,Command); }
                else if (Active) { using (var key = Registry.CurrentUser.OpenSubKey(Path,true)) key.DeleteValue(Value,false); }
            }
        }
    }

    internal sealed class Settings : Form
    {
        [DllImport("user32.dll", ExactSpelling=true)]
        static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);
        static Cursor SystemHand()
        {
            // WinForms embeds a monochrome hand. IDC_HAND follows the Windows cursor scheme.
            IntPtr handle=LoadCursorW(IntPtr.Zero,new IntPtr(32649));
            return handle==IntPtr.Zero ? Cursors.Default : new Cursor(handle);
        }
        static readonly Cursor Hand=SystemHand();
        readonly Config config;
        Look look;
        Label state, device, latest;
        Button enabled, test;
        readonly Button[] binds = new Button[10];
        readonly Dictionary<int,Font> fonts = new Dictionary<int,Font>();
        readonly ToolTip tips = new ToolTip();
        float scale;
        int page,side;
        bool glass;
        internal void CheckGlass()
        {
            if(!glass || GlassBridge.state(Handle)>0) return;
            StopGlass();
            look.Apply(Handle);
        }
        void StopGlass()
        {
            if(!glass) return;
            glass=false;
            GlassBridge.detach(Handle);
        }
        void ApplyMaterial()
        {
            if(!Visible) return;
            if(look.material=="glass")
            {
                if(!glass) glass=GlassBridge.Start(Handle,look);
                else GlassBridge.Configure(look);
            }
            else StopGlass();
            look.Apply(Handle,glass);
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if(Visible && look!=null) ApplyMaterial();
            else StopGlass();
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            StopGlass();
            base.OnHandleDestroyed(e);
        }
        public bool Testing;
        public Action Changed = delegate {};
        public Action Quit = delegate {};
        public Action ResetGesture = delegate {};
        public string DeviceText="", EventText="", Status="", Error="";
        public bool ClosingApp;
        public Settings(Config config, Look look, Icon icon)
        {
            this.config = config;
            Text = "Glide  ·  RustyFiles";
            Icon = icon;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScroll = true;
            KeyPreview = true;
            Reload(look);
        }
        int P(int x) { return (int)Math.Round(scale*x); }
        Rectangle Rect(int x,int y,int w,int h) { return new Rectangle(P(x),P(y),P(w),P(h)); }
        void Round(Control c,int radius)
        {
            int d=P(radius*2), x=c.Width-d, y=c.Height-d;
            using(var path=new GraphicsPath())
            {
                path.AddArc(0,0,d,d,180,90);
                path.AddArc(x,0,d,d,270,90);
                path.AddArc(x,y,d,d,0,90);
                path.AddArc(0,y,d,d,90,90);
                path.CloseFigure();
                c.Region=new Region(path);
            }
        }
        Font Type(int pixels, bool bold)
        {
            int key=bold?-pixels:pixels;
            Font f;
            if(!fonts.TryGetValue(key,out f))
                fonts[key]=f=new Font(look.font,P(pixels),bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
            return f;
        }
        Label LabelAt(Control host,int x,int y,int w,int h,string text,int size,bool bold,Color ink)
        {
            var l=new Label { Bounds=Rect(x,y,w,h), AutoEllipsis=true, Font=Type(size,bold),
                BackColor=host.BackColor, ForeColor=ink, Text=text, TextAlign=ContentAlignment.MiddleLeft, UseMnemonic=false };
            host.Controls.Add(l);
            return l;
        }
        Button Btn(Control host,int x,int y,int w,int h,string text,Action action)
        {
            var b=new Button { Bounds=Rect(x,y,w,h), Text=text, AutoEllipsis=true, Font=Type(14,false),
                FlatStyle=FlatStyle.Flat, ForeColor=look.Text, BackColor=look.Field,
                UseMnemonic=false, Cursor=Hand, UseVisualStyleBackColor=false };
            Round(b,5);
            b.FlatAppearance.BorderSize=0;
            b.Click+=delegate { action(); };
            host.Controls.Add(b);
            return b;
        }
        Panel Box(int x,int y,int w,int h)
        {
            var p=new Panel { Bounds=Rect(x,y,w,h),BackColor=look.Card };
            if(x>0) Round(p,8);
            Controls.Add(p);
            return p;
        }
        void Rule(Control host,int y)
        {
            host.Controls.Add(new Panel { Bounds=new Rectangle(P(16),P(y),host.Width-P(32),1), BackColor=look.Border });
        }
        void Check(Panel host,int y,string title,bool initial,Action<bool> action)
        {
            var cb = new CheckBox { Bounds=Rect(18,y,550,40), Checked=initial, Font=Type(14,false),
                FlatStyle=FlatStyle.Flat, Appearance=Appearance.Button, TextAlign=ContentAlignment.MiddleLeft,
                Padding=new Padding(0,0,P(60),0), AutoEllipsis=true, Text=title, Cursor=Hand, BackColor=look.Card,
                ForeColor=look.Text, UseMnemonic=false, AccessibleName=title };
            cb.FlatAppearance.BorderSize=0;
            cb.FlatAppearance.CheckedBackColor=look.Card;
            cb.FlatAppearance.MouseOverBackColor=look.Field;
            cb.Paint+=delegate(object sender,PaintEventArgs e) {
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                Color track=cb.Checked?look.Accent:Look.Mix(look.Card,look.Text,0.32f);
                using(var pen=new Pen(track,P(20)) { StartCap=LineCap.Round, EndCap=LineCap.Round })
                    e.Graphics.DrawLine(pen,P(516),P(20),P(536),P(20));
                using(var brush=new SolidBrush(cb.Checked?look.AccentText:look.Text))
                    e.Graphics.FillEllipse(brush,Rect(cb.Checked?530:510,14,12,12));
            };
            bool busy = false;
            cb.CheckedChanged += delegate {
                if (busy) return;
                try { action(cb.Checked); }
                catch (Exception e) { busy=true; cb.Checked=!cb.Checked; busy=false; Error=e.Message; UpdateLabels(); }
            };
            host.Controls.Add(cb);
        }
        void Number(Panel panel,int y,string title,int min,int max,int value,Action<int> set,string tip,bool ms=false)
        {
            var lab=LabelAt(panel,18,y,385,44,title,14,false,look.Text);
            var n=new NumericUpDown { Minimum=min, Maximum=max, Value=value, Increment=ms?5:1,
                Bounds=Rect(426,y+9,88,27), BorderStyle=BorderStyle.FixedSingle, Font=Type(15,false),
                BackColor=look.Field, ForeColor=look.Text, AccessibleName=title, TextAlign=HorizontalAlignment.Center };
            n.ValueChanged+=delegate { set((int)n.Value); Changed(); };
            panel.Controls.Add(n);
            LabelAt(panel,524,y,46,44,ms?L.T("мс","ms"):L.T("мм","mm"),13,false,look.Sub);
            tips.SetToolTip(lab,tip);
            tips.SetToolTip(n,tip);
        }
        void Choose(Gesture g)
        {
            Button b=binds[(int)g];
            var menu = new ContextMenuStrip { ShowImageMargin=false, ShowCheckMargin=true, Font=b.Font,
                BackColor=look.Card, ForeColor=look.Text, Renderer=new MenuStyle(look) };
            foreach (Operation key in Enum.GetValues(typeof(Operation)))
            {
                Operation op=key;
                var item = new ToolStripMenuItem(L.Action(op)) { Checked=config.Get(g)==op, AutoSize=true };
                item.Click += delegate {
                    config.Bindings[g.ToString()]=op.ToString();
                    Changed();
                    UpdateLabels();
                };
                menu.Items.Add(item);
            }
            menu.Closed += delegate { if(IsHandleCreated) BeginInvoke((Action)menu.Dispose); };
            menu.Show(b,0,b.Height);
        }
        sealed class MenuStyle : ToolStripProfessionalRenderer
        {
            readonly Look look;
            public MenuStyle(Look look) { this.look=look; RoundedEdges=false; }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                using (var brush=new SolidBrush(e.Item.Selected?Look.Mix(look.Card,look.Accent,0.24f):look.Card))
                    e.Graphics.FillRectangle(brush,new Rectangle(Point.Empty,e.Item.Size));
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor=look.Text; base.OnRenderItemText(e);
            }
        }
        internal void SelectPage(int section,int group)
        {
            page=section;
            side=group;
            Reload(look);
        }
        void Navigation()
        {
            var rail=Box(0,0,194,546);
            rail.BackColor=Look.Mix(look.Back,look.Card,0.48f);
            var logo=new PictureBox { Bounds=Rect(16,20,34,34),Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom };
            logo.Disposed+=delegate { logo.Image.Dispose(); };
            rail.Controls.Add(logo);
            LabelAt(rail,59,12,115,30,"Glide",21,true,look.Text);
            LabelAt(rail,60,40,126,18,"RustyFiles   ·   "+typeof(Settings).Assembly.GetName().Version.ToString(3),12,false,look.Sub);
            string[] names={ L.T("Жесты","Gestures"),L.T("Чувствительность","Sensitivity"),L.T("Общие","General") };
            for(int i=0;i<3;i++)
            {
                int index=i;
                var b=Btn(rail,10,84+i*46,174,40,names[i],()=>SelectPage(index,side));
                b.TextAlign=ContentAlignment.MiddleLeft;
                b.Padding=new Padding(P(12),0,0,0);
                b.BackColor=i==page?Look.Mix(rail.BackColor,look.Accent,0.13f):rail.BackColor;
                if(i==page)
                {
                    b.Font=Type(14,true);
                    b.Paint+=delegate(object sender,PaintEventArgs e) {
                        using(var pen=new Pen(look.Accent,P(3))) e.Graphics.DrawLine(pen,P(2),P(10),P(2),P(30));
                    };
                }
            }
            Rule(rail,438);
            Btn(rail,10,451,174,38,L.T("Скрыть окно","Hide window"),HidePanel).BackColor=rail.BackColor;
            Btn(rail,10,492,174,38,L.T("Выйти","Quit"),()=>Quit()).BackColor=rail.BackColor;
            var header=Box(212,12,586,64);
            header.BackColor=look.Back;
            LabelAt(header,0,0,370,34,names[page],23,true,look.Text);
            state=LabelAt(header,0,35,395,26,"",13,false,look.Sub);
            enabled=Btn(header,408,13,178,36,"",()=>{config.Enabled=!config.Enabled; Changed();UpdateLabels();});
        }
        void Gestures()
        {
            var tabs=Box(212,88,586,44);
            for(int i=0;i<2;i++)
            {
                int index=i;
                var tab=Btn(tabs,4+i*290,4,288,36,i==0?L.T("Три пальца","Three fingers"):L.T("Четыре пальца","Four fingers"),()=>SelectPage(0,index));
                tab.BackColor=side==i?Look.Mix(look.Card,look.Accent,0.17f):look.Card;
                if(i==side)
                {
                    tab.Font=Type(14,true);
                    tab.Paint+=delegate(object sender,PaintEventArgs e) {
                        using(var pen=new Pen(look.Accent,P(3))) e.Graphics.DrawLine(pen,P(120),P(35),P(168),P(35));
                    };
                }
            }
            var panel=Box(212,144,586,270);
            string[] symbols={"↑","↓","←","→","○"};
            for(int i=0;i<5;i++)
            {
                Gesture g=(Gesture)(side*5+i);
                int y=i*54;
                if(i>0) Rule(panel,y);
                var mark=LabelAt(panel,12,y+3,35,46,symbols[i],20,false,look.Dark?look.Accent:look.Text);
                mark.TextAlign=ContentAlignment.MiddleCenter;
                mark.AutoEllipsis=false;
                LabelAt(panel,55,y+3,166,46,L.Direction(g),14,false,look.Text);
                var b=Btn(panel,224,y+9,346,36,"",()=>Choose(g));
                b.TextAlign=ContentAlignment.MiddleLeft;
                b.Padding=new Padding(P(9),0,P(24),0);
                b.AccessibleName=L.GestureName(g);
                b.Paint+=delegate(object sender,PaintEventArgs e) {
                    int x=b.Width-P(18), cy=b.Height/2;
                    using(var pen=new Pen(look.Sub,1.4f*scale))
                    {
                        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                        e.Graphics.DrawLines(pen,new[] { new Point(x-P(4),cy-P(2)),new Point(x,cy+P(2)),new Point(x+P(4),cy-P(2)) });
                    }
                };
                binds[(int)g]=b;
            }
        }
        void Sensitivity()
        {
            var p=Box(212,88,586,326);
            LabelAt(p,18,5,550,26,L.T("Переключение окон","App switching"),13,true,look.Sub);
            Number(p,30,L.T("Вбок · 3 пальца","3-finger swipe ↔"),3,20,config.WindowSwipe,x=>config.WindowSwipe=x,
                L.T("Длина движения в сторону для начала жеста тремя пальцами.","Horizontal distance to start a three-finger gesture."));
            Number(p,74,L.T("Шаг выбора","Window step"),6,35,config.Step,x=>config.Step=x,
                L.T("Расстояние до соседнего окна после появления панели.","Distance per window once the panel is visible."));
            Number(p,118,L.T("Задержка панели","Panel delay"),0,300,config.PanelDelay,x=>config.PanelDelay=x,
                L.T("Для резкого свайпа Glide ждёт отпускания до 120 мс. Ноль отключает ожидание для всех свайпов.","Fast flicks allow up to 120 ms to lift for a direct switch. Zero opens the panel immediately."),true);
            Rule(p,164);
            LabelAt(p,18,168,550,26,L.T("Другие жесты","Other gestures"),13,true,look.Sub);
            Number(p,193,L.T("Другие свайпы","Other swipes"),4,30,config.Swipe,x=>config.Swipe=x,
                L.T("Уменьшите, если короткие свайпы пропускаются.","Lower to recognize shorter swipes."));
            Number(p,237,L.T("Длительность касания","Tap duration"),100,500,config.Tap,x=>config.Tap=x,
                L.T("Максимальное время до отрыва пальцев.","Maximum time until lift."),true);
            if(NativeSwipes) LabelAt(p,18,280,550,42,L.T("Горизонтальные свайпы четырьмя пальцами обрабатывает Windows.","Windows handles horizontal four-finger swipes."),13,false,look.Sub);
            else Number(p,280,L.T("Смена рабочего стола","Desktop swipe"),3,30,config.DesktopSwipe,x=>config.DesktopSwipe=x,
                L.T("Расстояние для смены рабочего стола.","Swipe distance for switching desktops."));
        }
        bool NativeSwipes { get { return config.Get(Gesture.Left4)==Operation.Windows && config.Get(Gesture.Right4)==Operation.Windows; } }
        void General()
        {
            var p=Box(212,88,586,326);
            Check(p,2,L.T("Только когда RustyFiles заменяет Explorer","Only when RustyFiles replaces Explorer"),config.OnlyShell,v=>{config.OnlyShell=v;Changed();});
            Check(p,42,L.T("Приостанавливать жесты, пока запущен Touch","Pause gestures while Touch is running"),config.PauseForTouch,v=>{config.PauseForTouch=v;Changed();});
            if(!Program.Isolated)
                Check(p,82,L.T("Запускать при входе в Windows","Start at sign-in"),Startup.Active,v=>Startup.Active=v);
            else LabelAt(p,18,82,530,40,L.T("Тестовый профиль","Test profile"),14,false,look.Sub);
            Check(p,122,L.T("Показывать значок в трее","Show tray icon"),config.ShowTrayIcon,v=>{config.ShowTrayIcon=v;Changed();});
            Rule(p,164);
            Check(p,166,L.T("Переключатель RustyFiles","RustyFiles window switcher"),config.RustySwitcher,v=>{config.RustySwitcher=v;Changed();});
            Check(p,206,L.T("Прозрачный фон переключателя при свайпе","Transparent switcher background for swipes"),config.PanelGlass,v=>{config.PanelGlass=v;Changed();});
            Rule(p,248);
            Btn(p,16,264,326,40,L.T("Сенсорная панель Windows","Windows touchpad settings")+"  ↗",delegate {
                try { using (System.Diagnostics.Process.Start("ms-settings:devices-touchpad")) {} }
                catch(Exception ex) { Error=ex.Message; UpdateLabels(); }
            });
            Btn(p,356,264,214,40,L.T("Сбросить жесты","Reset gestures"),ResetDefaults);
        }
        void ResetDefaults()
        {
            var fresh = new Config();
            config.DesktopSwipe=fresh.DesktopSwipe;
            config.Swipe=fresh.Swipe; config.Step=fresh.Step; config.Tap=fresh.Tap;
            config.WindowSwipe=fresh.WindowSwipe; config.PanelDelay=fresh.PanelDelay;
            config.Bindings=fresh.Bindings;
            config.RustySwitcher=fresh.RustySwitcher;
            config.PanelGlass=fresh.PanelGlass;
            Changed();
            Reload(look);
        }
        public void Reload(Look current)
        {
            SuspendLayout();
            tips.RemoveAll();
            Array.Clear(binds,0,binds.Length);
            while(Controls.Count>0) Controls[0].Dispose();
            ClearFonts();
            if(glass && look.Dark!=current.Dark) StopGlass();
            look=current;
            BackColor=look.Back;
            using(var g=CreateGraphics()) scale=g.DpiX/96f * look.text_percent/100f;
            Size area=Screen.FromHandle(Handle).WorkingArea.Size;
            ClientSize=new Size(Math.Min(P(818),area.Width-44),Math.Min(P(546),area.Height-64));
            if(ClientSize.Height<P(546)) Width+=SystemInformation.VerticalScrollBarWidth;
            Navigation();
            if(page==0) Gestures();
            else if(page==1) Sensitivity();
            else General();
            var info=Box(212,426,586,76);
            device=LabelAt(info,16,9,374,26,"",13,false,look.Sub);
            latest=LabelAt(info,16,33,396,36,"",13,false,look.Text);
            test=Btn(info,418,20,152,36,"",()=>SetTest(!Testing));
            tips.SetToolTip(test,L.T("Распознавать жесты, не выполняя действия Glide.","Recognize gestures without running Glide actions."));
            LabelAt(this,212,506,586,30,L.T("Изменения сохраняются автоматически.","Changes are saved automatically."),12,false,look.Sub);
            UpdateLabels();
            ResumeLayout(true);
            ApplyMaterial();
        }
        public void UpdateLabels()
        {
            state.Text=Status;
            enabled.Text=config.Enabled?L.T("Жесты включены","Gestures on"):L.T("Жесты выключены","Gestures off");
            enabled.BackColor=config.Enabled?look.Accent:look.Field;
            enabled.ForeColor=config.Enabled?look.AccentText:look.Text;
            test.Text=Testing?L.T("Завершить тест","End test"):L.T("Проверить","Test mode");
            test.BackColor=Testing?look.Accent:look.Field;
            test.ForeColor=Testing?look.AccentText:look.Text;
            for(int i=0;i<10;i++) if(binds[i]!=null) binds[i].Text=L.Action(config.Get((Gesture)i));
            device.Text=DeviceText;
            latest.Text=Error.Length!=0 ? Error : EventText.Length!=0 ? EventText : Testing ?
                L.T("Сделайте жест. Glide только покажет результат.","Make a gesture. Glide will only show the result.") :
                page==2 ? L.T("Чтобы вернуться в настройки, снова откройте Glide.","Open Glide again to return to settings.") :
                page==0 && side==1 && NativeSwipes ? L.T("Отдачу на границе рабочего стола задаёт Windows.","Windows controls the animation at the edge.") :
                L.T("Проведите тремя пальцами вниз, затем вверх, чтобы вернуть окна.","Swipe down with three fingers, then up to restore windows.");
            latest.ForeColor=Error.Length!=0? (look.Dark?Color.LightSalmon:Color.DarkRed) : look.Text;
        }
        public void SetTest(bool value)
        {
            Testing=value; EventText=""; ResetGesture(); UpdateLabels();
        }
        public void OpenPanel()
        {
            Show();
            if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
            Activate();
        }
        public void HidePanel() { if(Testing && !Program.Isolated) SetTest(false); Hide(); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(!ClosingApp && e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; HidePanel(); }
            base.OnFormClosing(e);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.KeyCode==Keys.Escape) { e.Handled=true; HidePanel(); }
            base.OnKeyDown(e);
        }
        void ClearFonts() { foreach (var font in fonts.Values) font.Dispose(); fonts.Clear(); }
        protected override void Dispose(bool disposing)
        {
            if(disposing) { StopGlass(); tips.Dispose(); ClearFonts(); }
            base.Dispose(disposing);
        }
    }
}
