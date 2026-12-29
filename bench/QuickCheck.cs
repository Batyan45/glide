using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RustyGestures
{
    // This test executable compiles Actions.cs against the same clock as the input frames.
    sealed class Stopwatch
    {
        public static long Now;
        long start;

        public void Restart() { start = Now; }
        public long ElapsedMilliseconds { get { return Now - start; } }
    }

    class RfSwitcher : IDisposable
    {
        public static int starts, picks, aborts;
        public bool Running;

        public RfSwitcher(Action<string> report, Config config) { }

        public void Begin(int direction)
        {
            starts++;
            Running = true;
        }

        public bool NavigationReady() { return Running; }
        public void Move(int x, int y) { }

        public void Finish(bool abort)
        {
            if (!Running) return;

            if (abort)
                aborts++;
            else
                picks++;

            Running = false;
        }

        public void Dispose() { }
    }

    class Native
    {
        public static int front = 1;

        public static bool SlideVisible() { return false; }
        public static IntPtr GetForegroundWindow() { return (IntPtr)front; }
        public static string CurrentDesktop() { return "home"; }
        public static bool IsIconic(IntPtr h) { return false; }
        public static IntPtr GetAncestor(IntPtr h, int x) { return h; }
        public static bool Chord(params Keys[] k) { throw new Exception("shortcut"); }
    }

    class AppWindow
    {
        public static int chosen;
        public IntPtr Handle = (IntPtr)2;

        public static AppWindow Read(IntPtr h) { return null; }
        public static AppWindow Other(IntPtr h) { return new AppWindow(); }
        public void Focus() { chosen++; }
        public static List<AppWindow> List() { throw new Exception("unexpected list"); }
        public bool Down() { return false; }
    }

    class Desktop
    {
        public bool CanRestore(string s) { return false; }
        public bool Restore(string s, bool f, List<AppWindow> w) { return false; }
        public void Show(string s, List<AppWindow> w) { }
    }

    class Carousel : IDisposable
    {
        public AppWindow Selected { get { return null; } }
        public bool Visible { get { return false; } }

        public Carousel(List<AppWindow> l, Color c)
        {
            throw new Exception("unexpected carousel");
        }

        public void Step(int n) { }
        public void Show() { }
        public void Dispose() { }
    }

    class L
    {
        public static string T(string a, string b) { return b; }
    }

    class QuickCheck
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        [STAThread]
        static void Main()
        {
            var config = new Config();
            using (var actions = new Actions(message => { throw new Exception(message); }, config))
            {
                var recognizer = new Recognizer(config);
                recognizer.Begin = actions.Begin;
                recognizer.EnterGrid = (gesture, operation) =>
                    actions.EnterGrid(gesture, operation, recognizer.PanelDelay);
                recognizer.GridReady = () => actions.GridReady;
                recognizer.Finish = (gesture, operation) => actions.Run(operation);
                recognizer.Cancelled = actions.Cancel;
                recognizer.Superseded = actions.Cancel;

                Action<int, double, int> frame = (contacts, x, ms) =>
                {
                    Stopwatch.Now = ms;
                    actions.Contacts = contacts;
                    recognizer.Frame(contacts, x, 25, ms);
                    if (contacts == 3) actions.OpenHeld();
                };

                frame(3, 50, 0);
                frame(3, 54, 20);
                frame(2, 56, 55);
                frame(1, 50, 70);
                frame(0, 0, 85);
                Check(RfSwitcher.starts == 0 && AppWindow.chosen == 1, "direct");

                frame(3, 50, 100);
                frame(3, 53, 132);
                frame(2, 40, 134);
                Stopwatch.Now = 165;
                actions.OpenHeld(); // Timer tick while only two contacts remain.
                frame(3, 57, 166);
                frame(1, 53, 170);
                frame(0, 0, 190);
                Check(RfSwitcher.starts == 0 && AppWindow.chosen == 2, "bounce");

                frame(3, 50, 200);
                frame(3, 53, 232);
                Check(RfSwitcher.starts == 0, "held panel opened early");
                frame(3, 56, 250);
                Check(RfSwitcher.starts == 1, "held panel missed first frame after deadline");
                frame(3, 57, 270);
                frame(0, 0, 290);
                Check(RfSwitcher.starts == 1 && RfSwitcher.picks == 1 && AppWindow.chosen == 2,
                    "steady");

                frame(3, 50, 300);
                frame(3, 47, 332);
                Native.front = 3;
                frame(3, 45, 350);
                frame(0, 0, 360);
                Native.front = 1;
                Check(RfSwitcher.starts == 1 && RfSwitcher.picks == 1 && AppWindow.chosen == 2,
                    "stale focus");

                frame(3, 50, 400);
                frame(3, 46, 420);
                frame(4, 35, 435);
                frame(4, 26, 440);
                frame(0, 0, 445);
                Check(RfSwitcher.starts == 1 && RfSwitcher.picks == 1 && AppWindow.chosen == 2,
                    "4th contact");

                frame(4, 45, 460);
                frame(4, 65, 477);
                frame(0, 0, 489);
                Check(RfSwitcher.starts == 1 && AppWindow.chosen == 2, "Windows owns desktop swipe");

                config.PanelDelay = 0;
                frame(3, 50, 500);
                frame(3, 46, 520);
                Check(RfSwitcher.starts == 2, "immediate");
                frame(0, 0, 575);

                Console.WriteLine("PASS quick direct, bounce, single held launch, changed focus, fourth finger cancellation, explicit 0ms");
            }
        }
    }
}
