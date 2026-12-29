using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;

namespace RustyGestures
{
    internal static class Runner
    {
        [System.Runtime.InteropServices.DllImport("user32.dll",ExactSpelling=true)]
        static extern IntPtr LoadCursorW(IntPtr instance,IntPtr name);

        static void Layout(Control control)
        {
            var created = control.Handle;
            if((control is Button || control is CheckBox) &&
                control.Cursor.Handle!=LoadCursorW(IntPtr.Zero,new IntPtr(32649)))
                throw new Exception("Settings control does not use IDC_HAND");
            foreach(Control child in control.Controls) Layout(child);
            control.PerformLayout();
        }
        static void LanguagesAndLook()
        {
            string source=Environment.GetEnvironmentVariable("RUSTYFILES_LOOK");
            string file=Path.Combine(Path.GetTempPath(),"Glide-look-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                Environment.SetEnvironmentVariable("RUSTYFILES_LOOK",file);
                string[] codes={"ru-RU","en","tr-TR","de","es","fr","zh-Hans","ko-KR","xx"};
                string[] titles={"Жесты","Gestures","Hareketler","Gesten","Gestos","Gestes","手势","제스처","Gestures"};
                for(int i=0;i<codes.Length;i++)
                {
                    File.WriteAllText(file,"{\"language\":\""+codes[i]+"\",\"theme\":\"dark\",\"accent\":\"#C2B986\",\"text_percent\":125,\"material\":\"acrylic\",\"glass\":null,\"colors\":{\"card\":\"#2C2C2C\"}}");
                    var l=Look.Read(new[]{"--theme","light","--lang","fr"});
                    if(L.T("Жесты","Gestures")!=titles[i] || !l.Dark || l.Card.R!=44 || l.Accent.R!=194 || l.text_percent!=125)
                        throw new Exception("Look: "+codes[i]);
                    var names=new System.Collections.Generic.HashSet<string>();
                    foreach(Operation op in Enum.GetValues(typeof(Operation)))
                        if(!names.Add(L.Action(op))) throw new Exception("Duplicate action "+codes[i]);
                    using(var settings=new Settings(new Config(),l,SystemIcons.Application))
                    {
                        settings.SelectPage(0,1);
                        settings.SelectPage(1,1);
                        settings.SelectPage(2,1);
                        Layout(settings);
                    }
                }
                File.WriteAllText(file,"{\"theme\":\"light\",\"material\":\"glass\",\"glass\":{\"frost\":78,\"surface\":32}}");
                var glass=Look.Read(new string[0]);
                if(glass.Dark||glass.Glass("frost")!=78||glass.Glass("surface")!=32) throw new Exception("HyperGlass");
                File.Delete(file);
                if(!glass.Changed) throw new Exception("Look change detection");
                var cli=Look.Read(new[]{"--theme","black","--lang","tr","--future"});
                if(cli.material!="solid" || L.T("Жесты","Gestures")!="Hareketler") throw new Exception("CLI fallback");
            }
            finally
            {
                Environment.SetEnvironmentVariable("RUSTYFILES_LOOK",source);
                if(File.Exists(file)) File.Delete(file);
            }
            Console.WriteLine("PASS 8 languages, fallback, all pages, CLI and look.json");
        }
        static void StoreManifest()
        {
            string root=Path.Combine(Path.GetTempPath(),"Glide-store-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string file=Path.Combine(root,"installed.json");
            try
            {
                if(StoreUpdate.Installed(root)!=null) throw new Exception("Missing store manifest");
                foreach(string invalid in new[] { "{", "{}", "{\"version\":\"1.6.3\",\"exe\":\"other.exe\"}",
                    "{\"version\":\"../1.6.3\",\"exe\":\"rfglide.exe\"}", "{\"version\":\"1.6\",\"exe\":\"rfglide.exe\"}" })
                {
                    File.WriteAllText(file,invalid);
                    if(StoreUpdate.Installed(root)!=null) throw new Exception("Invalid store manifest");
                }
                File.WriteAllText(file,"{\"version\":\"1.6.10\",\"exe\":\"rfglide.exe\"}");
                if(StoreUpdate.Installed(root)!=new Version(1,6,10)) throw new Exception("Store version");
                Console.WriteLine("PASS store version and executable validation");
            }
            finally { File.Delete(file); Directory.Delete(root); }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Program.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Array.IndexOf(args,"--windows") >= 0) { WindowTests.Run(); return; }
            HidTests.Run();
            GestureTests.Run();
            GridTests.Run();
            StoreManifest();
            Console.WriteLine("PASS GestureTests + HidTests + GridTests");
            LanguagesAndLook();
            string description="";
            Console.WriteLine("RF path exists={0}, shell={1}, owner={2}, tray={3}, Touch={4}",
                File.Exists(Actions.RfPath),Native.IsRfShell(),Native.Owner(Native.GetShellWindow()),Native.Owner(Native.FindWindow("Shell_TrayWnd",null)), Native.TouchRunning());
            using (var pad=new Touchpad((n,x,y)=>{}, s=>description=s)) pad.Start();
            Console.WriteLine(description);
            bool preview=Array.IndexOf(args,"--preview")>=0;
            if(preview)
                Environment.SetEnvironmentVariable("RUSTYFILES_LOOK",Path.GetFullPath("tests/preview.json"));
            var look=Look.Read(args);
            using (var window=new Settings(new Config(),look,Icon.ExtractAssociatedIcon(Application.ExecutablePath)))
            {
                window.DeviceText=preview ? "Precision Touchpad" : L.Device(description);
                window.Status=preview || Native.IsRfShell()?L.T("Оболочка rustyfiles  ·  активно","rustyfiles shell  ·  active"):"rustyfiles";
                window.UpdateLabels();
                window.SetTest(true);
                if(!window.Testing) throw new Exception("Toggle");
                window.SetTest(false);
                window.Reload(look);
                Layout(window);
                if(preview)
                {
                    Directory.CreateDirectory("docs/images");
                    string[] previews={"gestures.png","desktops.png","sensitivity.png","general.png"};
                    for(int i=0;i<previews.Length;i++)
                    using (var bmp=new Bitmap(window.ClientSize.Width,window.ClientSize.Height))
                    {
                        if(i>0) { window.SelectPage(i-1,1); Layout(window); }
                        window.FormBorderStyle=FormBorderStyle.None;
                        window.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));
                        bmp.Save(Path.Combine("docs/images",previews[i]));
                    }
                }
                Console.WriteLine("PASS Settings & theme: {0}, {1}, {2}%, {3}",look.theme,look.language,look.text_percent,look.font);
            }
        }
    }
}
