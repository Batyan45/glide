using System;
using System.Collections.Generic;
using System.IO;
using Windows.Data.Json;

namespace RustyGestures
{
    internal enum Gesture { Up3, Down3, Left3, Right3, Tap3, Up4, Down4, Left4, Right4, Tap4 }
    internal enum Operation {
        None, Desktop, RestoreOrView, NextApp, PrevApp, Search, NextDesk, PrevDesk,
        Notifications, Overview, Minimize, Restore, PlayPause, VolumeUp, VolumeDown,
        Mute, Back, Forward, NextTab, PrevTab, Files, Windows
    }

    internal sealed class Config
    {
        public bool Enabled = true, OnlyShell = true, PauseForTouch = true, RustySwitcher = true;
        public bool PanelGlass, ShowTrayIcon;
        public int Swipe = 10, WindowSwipe = 3, DesktopSwipe = 6, Step = 10, PanelDelay = 35, Tap = 250;
        public Dictionary<string,string> Bindings = new Dictionary<string,string>();

        public Config()
        {
            Operation[] defaults = { Operation.RestoreOrView, Operation.Desktop, Operation.PrevApp, Operation.NextApp, Operation.Search,
                Operation.RestoreOrView, Operation.Desktop, Operation.Windows, Operation.Windows, Operation.Notifications };
            for (int i = 0; i < defaults.Length; ++i) Bindings[((Gesture)i).ToString()] = defaults[i].ToString();
        }

        public Operation Get(Gesture gesture)
        {
            string value;
            Operation result;
            if (Bindings == null || !Bindings.TryGetValue(gesture.ToString(), out value) ||
                !Enum.TryParse(value, out result) || !Enum.IsDefined(typeof(Operation), result) || result.ToString() != value) return Operation.None;
            return result;
        }

        public static Config Read(string path)
        {
            if (!File.Exists(path)) return new Config();
            var c=new Config();
            try
            {
                var json=JsonObject.Parse(File.ReadAllText(path));
                foreach (var pair in json)
                {
                    var v=pair.Value;
                    switch(pair.Key)
                    {
                        case "Enabled": c.Enabled=v.GetBoolean(); break;
                        case "OnlyShell": c.OnlyShell=v.GetBoolean(); break;
                        case "PauseForTouch": c.PauseForTouch=v.GetBoolean(); break;
                        case "RustySwitcher": c.RustySwitcher=v.GetBoolean(); break;
                        case "PanelGlass": c.PanelGlass=v.GetBoolean(); break;
                        case "ShowTrayIcon": c.ShowTrayIcon=v.GetBoolean(); break;
                        case "Swipe": c.Swipe=Number(v); break;
                        case "WindowSwipe": c.WindowSwipe=Number(v); break;
                        case "DesktopSwipe": c.DesktopSwipe=Number(v); break;
                        case "Step": c.Step=Number(v); break;
                        case "PanelDelay": c.PanelDelay=Number(v); break;
                        case "Tap": c.Tap=Number(v); break;
                        case "Bindings":
                            c.Bindings.Clear();
                            foreach(var item in v.GetObject()) c.Bindings[item.Key]=item.Value.GetString();
                            break;
                    }
                }
                // The old default replayed the gesture as a second desktop shortcut.
                if (!json.ContainsKey("DesktopSwipe") && c.Get(Gesture.Left4)==Operation.NextDesk &&
                    c.Get(Gesture.Right4)==Operation.PrevDesk)
                    c.Bindings["Left4"]=c.Bindings["Right4"]="Windows";
            }
            catch(Exception ex) { throw new InvalidDataException("settings.json",ex); }
            if (c.Swipe < 4 || c.Swipe > 30 || c.Step < 6 || c.Step > 35 ||
                c.WindowSwipe < 3 || c.WindowSwipe > 20 || c.DesktopSwipe < 3 || c.DesktopSwipe > 30 ||
                c.PanelDelay < 0 || c.PanelDelay > 300 ||
                c.Tap < 100 || c.Tap > 500)
                throw new InvalidDataException("settings.json");
            return c;
        }

        static int Number(IJsonValue value)
        {
            double n=value.GetNumber();
            if(n!=Math.Truncate(n)) throw new InvalidDataException("settings.json");
            return checked((int)n);
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            var json=new JsonObject();
            json.SetNamedValue("Enabled",JsonValue.CreateBooleanValue(Enabled));
            json.SetNamedValue("OnlyShell",JsonValue.CreateBooleanValue(OnlyShell));
            json.SetNamedValue("PauseForTouch",JsonValue.CreateBooleanValue(PauseForTouch));
            json.SetNamedValue("RustySwitcher",JsonValue.CreateBooleanValue(RustySwitcher));
            json.SetNamedValue("PanelGlass",JsonValue.CreateBooleanValue(PanelGlass));
            json.SetNamedValue("ShowTrayIcon",JsonValue.CreateBooleanValue(ShowTrayIcon));
            json.SetNamedValue("Swipe",JsonValue.CreateNumberValue(Swipe));
            json.SetNamedValue("WindowSwipe",JsonValue.CreateNumberValue(WindowSwipe));
            json.SetNamedValue("DesktopSwipe",JsonValue.CreateNumberValue(DesktopSwipe));
            json.SetNamedValue("Step",JsonValue.CreateNumberValue(Step));
            json.SetNamedValue("PanelDelay",JsonValue.CreateNumberValue(PanelDelay));
            json.SetNamedValue("Tap",JsonValue.CreateNumberValue(Tap));
            var bindings=new JsonObject();
            foreach(var p in Bindings) bindings.SetNamedValue(p.Key,JsonValue.CreateStringValue(p.Value));
            json.SetNamedValue("Bindings",bindings);
            File.WriteAllText(temp,json.Stringify());
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    // Contacts belong to one stroke until lift. Times use monotonic milliseconds.
    internal sealed class Recognizer
    {
        public Action Begin = delegate {};
        public Func<Gesture,Operation,bool> EnterGrid = delegate {return false;};
        public Func<bool> GridReady = delegate {return true;};
        public Action<int,int> MoveGrid = delegate {};
        public Action<Gesture,Operation,int> Preview = delegate {};
        public Action<Gesture,Operation> Finish = delegate {};
        public Action Cancelled = delegate {};
        // Stop a provisional app preview without discarding the original desktop.
        public Action Superseded = delegate {};
        readonly Config config;
        int peak, count;
        double x0, y0, lastStep, lastRow, fourDx, fourDy;
        bool grid, rowNavigation, anchored;
        long start, last, liftedAt, nextStep, threeAt;
        const int FlickMs = 120;
        public int PanelDelay { get; private set; }
        bool blocked, lifting, tap, fired, cycling;
        Gesture gesture;
        Operation operation, left4, right4;
        public Recognizer(Config c) { config = c; }

        public void Reset()
        {
            if (peak >= 3) Cancelled();
            blocked = lifting = tap = fired = cycling = grid = rowNavigation = anchored = false;
            fourDx = fourDy = 0;
            count = peak = 0;
        }

        public void Expire(long now)
        {
            if ((count != 0 || blocked) && now - last > 650) Reset();
        }

        public void Frame(int n, double x, double y, long now)
        {
            Expire(now);
            last = now;
            if (n == 0)
            {
                if (!blocked && peak >= 3 && (fired || (tap && now - start <= config.Tap)))
                {
                    Gesture g = fired ? gesture : peak == 3 ? Gesture.Tap3 : Gesture.Tap4;
                    Operation op = fired ? operation : config.Get(g);
                    count = peak = 0;
                    Reset();
                    Finish(g, op);
                }
                else Reset();
                return;
            }
            if (blocked) return;
            // A late fourth finger can take over before the first panel movement.
            if (fired && peak == 3 && n == 4 && !anchored && now - threeAt <= FlickMs)
            {
                Superseded();
                tap = fired = cycling = grid = rowNavigation = false;
            }
            if (n < 0 || n > 4 || (fired && n > peak))
            {
                Reset();
                blocked = true;
                return;
            }
            if (count == 0) { tap = true; start = now; }
            if (n < count && !lifting) { lifting = true; liftedAt = now; }
            if (n > count && lifting)
            {
                tap = false;
                // A contact may disappear for a frame. Never count the centroid jump.
                if (n >= peak && n >= 3 && now-liftedAt <= 60)
                {
                    lifting = false;
                    lastStep = x; lastRow = y;
                }
            }
            if (n > peak)
            {
                if (now - start > 150) tap = false;
                if (n >= 3 && peak < 3) { threeAt=now; Begin(); }
                if (n == 4)
                {
                    lifting = false;
                    left4 = config.Get(Gesture.Left4);
                    right4 = config.Get(Gesture.Right4);
                }
                peak = n;
            }
            if (n != count)
            {
                count = n;
                x0 = x; y0 = y;
                // Preserve distance across a dropout without counting the centroid jump.
                if (n == 4 && !fired) { x0 -= fourDx; y0 -= fourDy; }
                return;
            }
            double dx = x - x0, dy = y - y0, ax = Math.Abs(dx), ay = Math.Abs(dy);
            if (dx * dx + dy * dy >= 4) tap = false;
            if (peak < 3 || n != peak || lifting) return;

            if (!fired)
            {
                if (n == 4) { fourDx = dx; fourDy = dy; }
                if (Math.Max(ax, ay) < 1.35 * Math.Min(ax, ay)) return;
                int threshold = n==3 && ax>ay ? config.WindowSwipe : config.Swipe;
                if (n == 4 && ax > ay)
                {
                    Operation op = dx < 0 ? left4 : right4;
                    if (op == Operation.Windows || op == Operation.NextDesk || op == Operation.PrevDesk) threshold = config.DesktopSwipe;
                }
                if (Math.Max(ax,ay) < threshold) return;
                // Only clearly horizontal strokes can use the shorter 3 mm start.
                if (ax>ay && ax<4 && ax<2*ay) return;
                int direction = ax > ay ? (dx < 0 ? 2 : 3) : (dy < 0 ? 0 : 1);
                gesture = (Gesture)((n == 3 ? 0 : 5) + direction);
                operation = config.Get(gesture);
                fired = true;
                // Give fast flicks time to finish directly unless the delay was disabled.
                PanelDelay=config.PanelDelay;
                if(n==3 && direction>=2 && PanelDelay>0 && now>threeAt && ax >= (now-threeAt)*0.16)
                    PanelDelay=Math.Max(PanelDelay,FlickMs);
                grid = n==3 && config.RustySwitcher && EnterGrid(gesture,operation);
                cycling = !grid && direction >= 2 && (operation == Operation.NextApp || operation == Operation.PrevApp);
                lastStep = x;
                lastRow = y;
                nextStep = now + 90;
                rowNavigation = direction>=2;
                Preview(gesture, operation, cycling ? (operation == Operation.NextApp ? 1 : -1) : 0);
                return;
            }
            if (!grid && !cycling) return;
            // Motion before the first visible card belongs to opening, not navigation.
            if (grid && !anchored)
            {
                if(!GridReady()) return;
                anchored=true;
                lastStep=x; lastRow=y;
                nextStep=now;
                return;
            }
            if(now < nextStep) { lastStep=x; lastRow=y; return; }
            // Discard overshoot from coalesced reports.
            dx=x-lastStep;
            dy=grid && rowNavigation ? y-lastRow : 0;
            if(Math.Max(Math.Abs(dx), Math.Abs(dy)) < config.Step) return;
            bool backwards = (gesture==Gesture.Right3 || gesture==Gesture.Right4) && operation==Operation.PrevApp ||
                             (gesture==Gesture.Left3 || gesture==Gesture.Left4) && operation==Operation.NextApp;
            int horizontal = Math.Abs(dx)>=Math.Abs(dy) ? Math.Sign(dx)*(backwards ? -1 : 1) : 0;
            lastStep=x; lastRow=y; rowNavigation=true;
            nextStep=now+60;
            if(grid) MoveGrid(horizontal,horizontal==0 ? Math.Sign(dy) : 0);
            else Preview(gesture, operation, horizontal);
        }
    }
}
