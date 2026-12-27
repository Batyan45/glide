using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using Windows.Data.Json;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace RustyGestures
{
    internal sealed class Look
    {
        public string theme {get;set;}
        public string language {get;set;}
        public string accent {get;set;}
        public string font {get;set;}
        public string material {get;set;}
        public int text_percent;
        JsonObject colors, glass;
        public Color Back, Text, Sub, Card, Accent, AccentText, Border, Field;
        public bool Dark;
        public string Source;
        long Stamp;
        public bool Changed
        {
            get { return Modified(Source)!=Stamp; }
        }
        static long Modified(string path)
        {
            try { return File.Exists(path)?File.GetLastWriteTimeUtc(path).Ticks:0; }
            catch(IOException) { return 0; }
            catch(UnauthorizedAccessException) { return 0; }
        }

        static Color Hex(string s, Color fallback)
        {
            if (s == null || s.Length < 7 || s[0] != '#') return fallback;
            int value;
            if (!Int32.TryParse(s.Substring(1,6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)) return fallback;
            Color c = Color.FromArgb(255, Color.FromArgb(value));
            int alpha;
            if (s.Length == 9 && Int32.TryParse(s.Substring(7),NumberStyles.HexNumber,CultureInfo.InvariantCulture, out alpha))
                c = Mix(fallback,c,alpha/255f);
            return c;
        }

        public static Color Mix(Color a, Color b, float amount)
        {
            float t = 1 - amount;
            return Color.FromArgb((int)(a.R*t+b.R*amount),(int)(a.G*t+b.G*amount),(int)(a.B*t+b.B*amount));
        }

        Color Get(string key, Color fallback)
        {
            return colors == null ? fallback : Hex(colors.GetNamedString(key,""),fallback);
        }

        public int Glass(string key)
        {
            int fallback=key=="frost"?52:key=="refraction"?67:key=="saturation"?62:50;
            return glass==null?fallback:Math.Min(100,Math.Max(0,(int)glass.GetNamedNumber(key,fallback)));
        }

        internal static string Lookup()
        {
            var path = Environment.GetEnvironmentVariable("RUSTYFILES_LOOK");
            if (!String.IsNullOrWhiteSpace(path)) return path;
            string near = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\look.json"));
            if (File.Exists(near)) return near;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"rustyfiles-addons\look.json");
        }
        static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i+1 < args.Length ? args[i+1] : "";
        }
        public static Look Read(string[] args)
        {
            string path = Lookup();
            Look l = null;
            long stamp = Modified(path);
            try
            {
                if (stamp!=0)
                {
                    var o=JsonObject.Parse(File.ReadAllText(path));
                    l=new Look {
                        theme=o.GetNamedString("theme",Arg(args,"--theme")),
                        language=o.GetNamedString("language",Arg(args,"--lang")),
                        font=o.GetNamedString("font",""), accent=o.GetNamedString("accent",""),
                        material=o.GetNamedString("material","solid"), text_percent=(int)o.GetNamedNumber("text_percent",100),
                        colors=o.ContainsKey("colors") ? o.GetNamedObject("colors") : null,
                        glass=o.ContainsKey("glass") && o.GetNamedValue("glass").ValueType==JsonValueType.Object ? o.GetNamedObject("glass") : null
                    };
                }
            }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }
            if (l == null) l = new Look();
            l.Source = path;
            l.Stamp = stamp;
            string lang = l.language ?? Arg(args, "--lang");
            L.Use(lang);
            string theme = l.theme ?? Arg(args, "--theme");
            if (theme == "" || theme == "system")
            {
                try
                {
                    object light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme",1);
                    theme = Object.Equals(light,0) ? "dark" : "light";
                }
                catch (Exception) { theme = "light"; }
            }
            l.language=lang;
            l.theme=theme;
            if(theme=="black") l.material="solid";
            l.Dark = theme == "dark" || theme == "black";
            l.font = String.IsNullOrWhiteSpace(l.font) ? "Segoe UI" : l.font;
            if (l.text_percent < 80 || l.text_percent > 130) l.text_percent = 100;
            Color baseColor = theme == "black" ? Color.Black : l.Dark ? Color.FromArgb(26,27,30) : Color.FromArgb(244,245,248);
            l.Back = l.Get("window", baseColor);
            if(l.material=="glass")
                l.Back=Mix(l.Back,l.Get("content",l.Back),l.Glass("surface")/100f);
            l.Card = l.Get("card", l.Dark ? Color.FromArgb(40,41,46) : Color.White);
            l.Text = l.Get("text",l.Card);
            if(l.Text==l.Card) l.Text=l.Dark?Color.White:Color.FromArgb(28,29,32);
            l.Sub = l.Get("text_secondary",l.Back);
            if (l.Sub == l.Back) l.Sub = Mix(l.Back,l.Text,0.75f);
            l.Border = l.Get("border",l.Card);
            if(l.Border==l.Card) l.Border=Mix(l.Card,l.Text,0.13f);
            l.Field = l.Get("hover",l.Card);
            if(l.Field==l.Card) l.Field=Mix(l.Card,l.Text,0.055f);
            l.Accent = Hex(l.accent, l.Get("accent",l.Dark ? Color.FromArgb(108,225,195) : Color.FromArgb(13,105,91)));
            l.AccentText = (l.Accent.R*299+l.Accent.G*587+l.Accent.B*114) > 145000 ? Color.Black : Color.White;
            Color ink=l.Get("accent_text",l.Accent);
            if(ink!=l.Accent) l.AccentText=ink;
            return l;
        }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h,ref Native.Bounds margins);
        public void Apply(IntPtr h,bool glassActive=false)
        {
            int dark = Dark ? 1 : 0;
            Native.DwmSetWindowAttribute(h,20,ref dark,4);
            int type = material == "mica" ? 2 : material == "mica_alt" ? 4 :
                material == "acrylic" || material == "glass" ? 3 : 1;
            if(glassActive) type=1;
            int result=Native.DwmSetWindowAttribute(h,38,ref type,4);
            var margins=new Native.Bounds { Left=type!=1 && result==0?-1:0 };
            DwmExtendFrameIntoClientArea(h,ref margins);
        }
    }
}
