using System;
using System.Collections.Generic;
using System.IO;

namespace RustyGestures
{
    internal static class GestureTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Gesture test failed: " + message);
        }

        sealed class Trace
        {
            public readonly Recognizer R;
            public readonly List<int> Steps = new List<int>();
            public int Begun, Finished, Cancelled, Superseded;
            public Gesture LastGesture;
            public Operation LastOperation;

            public Trace(Config c)
            {
                R = new Recognizer(c);
                R.Begin = () => Begun++;
                R.Cancelled = () => Cancelled++;
                R.Superseded = () => Superseded++;
                R.Preview = (g, op, step) => {
                    Check(Begun > Finished + Cancelled, "preview outside a gesture");
                    LastGesture = g;
                    LastOperation = op;
                    Steps.Add(step);
                };
                R.Finish = (g, op) => {
                    Finished++;
                    LastGesture = g;
                    LastOperation = op;
                };
            }

            public void Lift(long t)
            {
                R.Frame(0, 0, 0, t);
                R.Frame(0, 0, 0, t + 1);
            }

            public void Expect(Gesture g, Operation op)
            {
                Check(Begun == 1 && Finished == 1 && Cancelled == 0, g + " must finish once");
                Check(LastGesture == g && LastOperation == op, g + " mapped to " + op);
            }
        }

        static void Defaults(Config c)
        {
            Check(c.Enabled && c.OnlyShell && c.PauseForTouch && c.RustySwitcher, "default safeguards");
            Check(!c.ShowTrayIcon, "tray icon hidden by default");
            int[] dx = { 0, 0, -1, 1, 0 }, dy = { -1, 1, 0, 0, 0 };
            Operation[] expected = {
                Operation.RestoreOrView, Operation.Desktop, Operation.PrevApp, Operation.NextApp, Operation.Search,
                Operation.RestoreOrView, Operation.Desktop, Operation.Windows, Operation.Windows, Operation.Notifications
            };
            for (int i = 0; i < expected.Length; i++)
            {
                int n = i < 5 ? 3 : 4, d = i % 5;
                var t = new Trace(c);
                t.R.Frame(n, 40, 30, 0);
                t.R.Frame(n, 40 + dx[d] * c.Swipe, 30 + dy[d] * c.Swipe, 30);
                t.R.Frame(n - 1, 8, 5, 50);
                t.R.Frame(1, 25, 32, 60);
                Check(t.Finished == 0, "wait for all contacts to lift");
                Check(t.Steps.Count == (d == 4 ? 0 : 1), "preview count " + (Gesture)i);
                if (d != 4)
                {
                    Check(t.LastGesture == (Gesture)i && t.LastOperation == expected[i], "preview binding " + i);
                    Check(t.Steps[0] == (n == 3 ? dx[d] : 0), "preview step " + i);
                }
                t.Lift(90);
                t.Expect((Gesture)i, expected[i]);
            }
        }

        static void Motion()
        {
            var c = new Config { Swipe = 8, Step = 10, Tap = 180 };
            c.Bindings["Left4"] = "NextApp";
            var t = new Trace(c);
            t.R.Frame(4, 70, 25, 0);
            t.R.Frame(4, 62.1, 25, 10);
            Check(t.Steps.Count == 0, "custom swipe threshold");
            t.R.Frame(4, 41, 24, 190);
            t.R.Frame(4, 33, 23, 220);
            t.R.Frame(4, 10, 23, 310);
            t.R.Frame(4, 25, 23, 390);
            Check(string.Join(",", t.Steps) == "1,1,-1", "inverted binding, large jump and reversal");
            t.Lift(410);
            t.Expect(Gesture.Left4, Operation.NextApp);

            t = new Trace(c);
            t.R.Frame(3, 12, 12, 0);
            t.R.Frame(3, 50, 12, 80);
            t.Lift(140);
            Check(t.Steps.Count == 1 && t.Steps[0] == 1, "quick flick only switches once");
            t.Expect(Gesture.Right3, Operation.NextApp);

            c.Bindings["Down3"] = "VolumeDown";
            t = new Trace(c);
            t.R.Frame(1, 10, 12, 0);
            t.R.Frame(2, 23, 14, 5);
            t.R.Frame(3, 38, 22, 10);
            Check(t.Steps.Count == 0, "centroid shifts when fingers join");
            t.R.Frame(3, 40, 33, 20);
            t.R.Frame(3, 80, 30, 30);
            t.R.Frame(3, 80, 5, 40);
            t.R.Frame(2, 30, 12, 50);
            t.R.Frame(3, 20, 12, 60);
            t.Lift(70);
            Check(t.Steps.Count == 1, "one-shot action locks direction");
            t.Expect(Gesture.Down3, Operation.VolumeDown);

            t = new Trace(c);
            t.R.Frame(3, 15, 15, 0);
            t.R.Frame(4, 44, 36, 20);
            t.R.Frame(4, 45, 36.5, 40);
            t.Lift(c.Tap);
            t.Expect(Gesture.Tap4, Operation.Notifications);
        }

        static void FourFingers()
        {
            var c = new Config();
            foreach (int sign in new[] { -1, 1 })
            {
                Gesture desktop = sign < 0 ? Gesture.Left4 : Gesture.Right4;
                Operation action = Operation.Windows;
                var t = new Trace(c);
                t.R.Frame(4, 40, 40, 0);
                t.R.Frame(4, 40 + sign * 5.9, 40, 20);
                Check(t.Steps.Count == 0, "four-finger threshold");
                t.R.Frame(4, 40 + sign * 6, 40, 30);
                t.R.Frame(4, 40 + sign * 26, 40, 80);
                t.R.Frame(3, 80, 20, 90);
                t.R.Frame(3, 30, 20, 100);
                t.R.Frame(2, 20, 20, 110);
                t.Lift(130);
                Check(t.Steps.Count == 1 && t.Superseded == 0, "no app selection on staggered lift");
                t.Expect(desktop, action);

                t = new Trace(c);
                int entries = 0;
                t.R.EnterGrid = (g, op) => { entries++; return true; };
                t.R.GridReady = () => false;
                t.R.MoveGrid = (x, y) => { throw new Exception("Moved a superseded preview"); };
                t.R.Frame(1, 15, 25, 0);
                t.R.Frame(3, 40, 35, 8);
                t.R.Frame(3, 40 + sign * 4, 35, 24);
                Check(entries == 1 && t.R.PanelDelay == 120, "preserve fast three-finger response");
                t.R.Frame(3, 40 + sign * 9, 35, 36);
                t.R.Frame(4, 65, 45, 48);
                Check(t.Superseded == 1 && t.Steps.Count == 1, "cancel app preview without a false desktop motion");
                t.R.Frame(4, 65 + sign * 6, 45, 72);
                t.R.Frame(3, 20, 50, 84);
                t.Lift(100);
                t.Expect(desktop, action);
                Check(entries == 1 && t.Steps.Count == 2 && t.Superseded == 1, "one takeover and one desktop action");

                t = new Trace(c);
                t.R.Frame(4, 45, 15, 0);
                t.R.Frame(4, 45 + sign * 3, 15, 20);
                t.R.Frame(3, 12, 44, 25);
                t.R.Frame(4, 70, 25, 40);
                t.R.Frame(4, 70 + sign * 2, 25, 44);
                Check(t.Steps.Count == 0, "ignore dropout jump");
                t.R.Frame(4, 70 + sign * 3, 25, 48);
                t.Lift(75);
                t.Expect(desktop, action);
            }

            var noise = new Trace(c);
            noise.R.Frame(3, 10, 10, 0);
            noise.R.Frame(3, 14, 10, 20);
            noise.R.Frame(4, 55, 20, 30);
            noise.R.Frame(3, 15, 10, 40);
            noise.Lift(60);
            Check(noise.Superseded == 1 && noise.Finished == 0, "no four-finger action without motion");

            foreach (bool anchored in new[] { false, true })
            {
                var late = new Trace(c);
                late.R.EnterGrid = (g, op) => true;
                late.R.GridReady = () => anchored;
                late.R.Frame(3, 20, 30, 0);
                late.R.Frame(3, 24, 30, 20);
                late.R.Frame(3, 25, 30, 60);
                late.R.Frame(4, 40, 50, anchored ? 80 : 121);
                late.R.Frame(4, 60, 50, 140);
                late.Lift(150);
                Check(late.Superseded == 0 && late.Finished == 0 && late.Cancelled == 1, "no takeover after navigation or deadline");
            }

            c.DesktopSwipe = 3;
            c.Bindings["Left4"] = "VolumeUp";
            var custom = new Trace(c);
            custom.R.Frame(4, 40, 30, 0);
            custom.R.Frame(4, 43, 32, 10);
            Check(custom.Steps.Count == 0, "reject ambiguous 3 mm desktop swipe");
            custom.R.Frame(4, 43, 30, 20);
            custom.Lift(40);
            custom.Expect(Gesture.Right4, Operation.Windows);
            custom = new Trace(c);
            custom.R.Frame(4, 40, 30, 0);
            custom.R.Frame(4, 34, 30, 20);
            Check(custom.Steps.Count == 0, "remapped four-finger gesture keeps general threshold");
            custom.R.Frame(4, 30, 30, 30);
            custom.Lift(40);
            custom.Expect(Gesture.Left4, Operation.VolumeUp);
        }

        static void Rejection()
        {
            var c = new Config { Swipe = 10, WindowSwipe = 10, Tap = 200 };
            for (int n = 1; n <= 2; n++)
            {
                var t = new Trace(c);
                t.R.Frame(n, 10, 20, 0);
                t.R.Frame(n, 60, 20, 50);
                t.Lift(90);
                Check(t.Begun == 0 && t.Steps.Count == 0 && t.Finished == 0, "one/two finger pass-through");
            }
            foreach (int[] p in new[] { new[] {2,0,45}, new[] {9,0,90}, new[] {20,18,90}, new[] {0,0,201} })
            {
                var t = new Trace(c);
                t.R.Frame(3, 10, 10, 0);
                t.R.Frame(3, 10 + p[0], 10 + p[1], 25);
                t.Lift(p[2]);
                Check(t.Steps.Count == 0 && t.Finished == 0 && t.Cancelled == 1, "reject ambiguous gesture");
            }
            foreach (int n in new[] { -1, 4, 5 })
            {
                var t = new Trace(c);
                t.R.Frame(3, 10, 10, 0);
                t.R.Frame(3, 30, 10, 10);
                t.R.Frame(n, 28, 16, 20);
                t.R.Frame(3, 30, 10, 30);
                t.Lift(40);
                Check(t.Finished == 0 && t.Cancelled == 1 && t.Begun == 1, "reject extra contact or palm");
                t.R.Frame(3, 15, 10, 55);
                t.Lift(100);
                Check(t.Finished == 1 && t.LastGesture == Gesture.Tap3, "rearm after cancellation");
            }
            var stale = new Trace(c);
            stale.R.Frame(3, 15, 10, 5000000000L);
            stale.R.Frame(3, 26, 10, 5000000010L);
            stale.R.Expire(5000000800L);
            stale.Lift(5000000801L);
            Check(stale.Finished == 0 && stale.Cancelled == 1, "stale preview cannot commit");
            var reset = new Trace(c);
            reset.R.Frame(4, 15, 10, 0);
            reset.R.Reset();
            reset.Lift(30);
            Check(reset.Finished == 0 && reset.Cancelled == 1, "reset while touching");
        }

        static void Settings()
        {
            string dir = Path.Combine(Path.GetTempPath(), "RustyGestures-tests-" + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(dir, "settings.json");
            try
            {
                Defaults(Config.Read(file));
                Directory.CreateDirectory(dir);
                File.WriteAllText(file,"{\"Swipe\":9,\"Step\":13}");
                var old=Config.Read(file);
                Check(old.RustySwitcher && old.WindowSwipe==3 && old.DesktopSwipe==6 && old.PanelDelay==35 && old.Step==13 && old.Swipe==9,"legacy settings");
                File.WriteAllText(file,"{\"WindowSwipe\":4,\"PanelDelay\":65}");
                old=Config.Read(file);
                Check(old.WindowSwipe==4 && old.PanelDelay==65 && !old.PanelGlass,"1.3 tuning and plain panel");
                File.WriteAllText(file,"{\"PanelGlass\":false}");
                old=Config.Read(file);
                Check(!old.PanelGlass && old.RustySwitcher && old.PanelDelay==35 && old.WindowSwipe==3,"minimal user profile");
                Defaults(old);
                File.WriteAllText(file,"{\"Bindings\":{\"Left4\":\"NextDesk\",\"Right4\":\"PrevDesk\"}}");
                var migrated=Config.Read(file);
                Check(migrated.Get(Gesture.Left4)==Operation.Windows && migrated.Get(Gesture.Right4)==Operation.Windows,"Windows owns legacy desktop gestures");
                var c = new Config { Enabled = false, OnlyShell = false, PauseForTouch = false, Swipe = 4, Step = 6, Tap = 100, WindowSwipe=3, DesktopSwipe=3, PanelDelay=0 };
                c.RustySwitcher=false;
                c.PanelGlass=true;
                c.ShowTrayIcon=true;
                c.Bindings["Right3"] = "Mute";
                c.Bindings["Down4"] = "None";
                c.Save(file);
                Config loaded = Config.Read(file);
                Check(!loaded.RustySwitcher && loaded.PanelGlass,"save panel preferences");
                Check(loaded.ShowTrayIcon,"show tray icon after restart");
                Check(!loaded.Enabled && !loaded.OnlyShell && !loaded.PauseForTouch, "saved flags");
                Check(loaded.Swipe == 4 && loaded.Step == 6 && loaded.Tap == 100 && loaded.PanelDelay==0 && loaded.WindowSwipe==3 && loaded.DesktopSwipe==3, "lower limits");
                Check(loaded.Get(Gesture.Right3) == Operation.Mute && loaded.Get(Gesture.Down4) == Operation.None,
                    "remapped and disabled actions");
                c.Swipe = 30; c.Step = 35; c.Tap = 500; c.WindowSwipe=20; c.DesktopSwipe=30; c.PanelDelay=300;
                c.ShowTrayIcon=false;
                c.Save(file);
                loaded = Config.Read(file);
                Check(!loaded.ShowTrayIcon,"hide tray icon after restart");
                Check(loaded.Swipe == 30 && loaded.Step == 35 && loaded.Tap == 500 && loaded.WindowSwipe==20 && loaded.PanelDelay==300 && loaded.DesktopSwipe==30, "overwrite and upper limits");
                Check(!File.Exists(file + ".tmp"), "temporary file after save");
                foreach (string value in new[] { "unknown", "999", "1", "Desktop, RestoreOrView", "", null })
                {
                    loaded.Bindings["Left4"] = value;
                    Check(loaded.Get(Gesture.Left4) == Operation.None, "unknown binding");
                }
                loaded.Bindings.Remove("Left4");
                Check(loaded.Get(Gesture.Left4) == Operation.None, "missing binding");
                foreach (string json in new[] {
                    "{\"ShowTrayIcon\":\"true\"}",
                    "{\"DesktopSwipe\":2}", "{\"DesktopSwipe\":31}", "{\"WindowSwipe\":2}", "{\"WindowSwipe\":21}", "{\"Swipe\":3}", "{\"Swipe\":31}", "{\"Step\":5}", "{\"Step\":36}",
                    "{\"PanelDelay\":-1}", "{\"PanelDelay\":301}", "{\"Tap\":99}", "{\"Tap\":501}", "{\"Bindings\":null}", "{"
                })
                {
                    File.WriteAllText(file, json);
                    bool rejected = false;
                    try { Config.Read(file); }
                    catch (InvalidDataException) { rejected = true; }
                    catch (ArgumentException) { rejected = true; }
                    catch (InvalidOperationException) { rejected = true; }
                    Check(rejected, "reject malformed settings " + json);
                }
            }
            finally
            {
                File.Delete(file + ".tmp");
                File.Delete(file);
                if (Directory.Exists(dir)) Directory.Delete(dir);
            }
        }

        public static void Run()
        {
            Motion();
            FourFingers();
            Rejection();
            Settings();
        }

#if GESTURE_TEST_MAIN
        static void Main()
        {
            Run();
            Console.WriteLine("Gesture and settings tests passed.");
        }
#endif
    }
}
