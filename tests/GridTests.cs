using System;
using System.Collections.Generic;
using System.IO;
using Windows.Data.Json;

namespace RustyGestures
{
    internal static class GridTests
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception("Grid: " + reason);
        }

        // Contact centroids in millimetres, times in milliseconds. No UI or key events.
        sealed class Trace
        {
            public readonly Recognizer R;
            public readonly Config Settings = new Config { Swipe = 10, Step = 10 };
            public int Starts, Entries, Finishes, Cancels;
            public readonly List<int> Previews = new List<int>();
            public readonly List<string> Moves = new List<string>();

            public Trace(Gesture expected, Operation action, bool available = true)
            {
                R = new Recognizer(Settings);
                R.Begin = () => Starts++;
                R.EnterGrid = (gesture, op) => {
                    Check(gesture == expected && op == action, "initial selection " + expected);
                    Entries++;
                    return available;
                };
                R.MoveGrid = (dx, dy) => {
                    Check(available && Entries == 1 && Finishes == 0 && Cancels == 0, "move outside grid");
                    Moves.Add(dx + ":" + dy);
                };
                R.Preview = (gesture, op, step) => {
                    Check(gesture == expected && op == action, "preview changed the binding");
                    Previews.Add(step);
                };
                R.Cancelled = () => Cancels++;
                R.Finish = (gesture, op) => {
                    Check(gesture == expected && op == action, "finish changed the binding");
                    Finishes++;
                };
                R.Frame(3, 50, 50, 0);
            }

            public void Lift(long time, bool cancel = false)
            {
                R.Frame(0, 0, 0, time);
                R.Frame(0, 0, 0, time + 1);
                Check(Starts == 1 && Entries == 1, "only one entry per stroke");
                Check(Previews.Count == 1 && Previews[0] == 0, "grid must not also step the fallback");
                Check(Finishes == (cancel ? 0 : 1) && Cancels == (cancel ? 1 : 0),
                    "exactly one finish or cancellation");
            }
        }

        static void Horizontal(int sign)
        {
            Gesture g = sign > 0 ? Gesture.Right3 : Gesture.Left3;
            Operation op = sign > 0 ? Operation.NextApp : Operation.PrevApp;
            var flick = new Trace(g, op);
            flick.R.Frame(3, 50 + sign * 10, 50, 35);
            flick.R.Frame(3, 50 + sign * 40, 50, 145);
            flick.Lift(160);
            Check(flick.Moves.Count == 0, "quick flick should use only the entry step");
            var held = new Trace(g,op);
            held.R.Frame(3,50+sign*12,50,40);
            held.R.Frame(3,50+sign*38,50,130);
            held.R.Frame(3,50+sign*38,50,360);
            held.Lift(410);
            Check(held.Moves.Count==0,"holding after a flick must not step");

            var t = new Trace(g, op);
            int x = 50 + sign * 10;
            t.R.Frame(3, x, 50, 40);
            t.R.Frame(3, x, 50, 240);
            t.R.Frame(3, x, 50, 620);
            t.R.Frame(3, x, 50, 950);
            Check(t.Entries == 1 && t.Moves.Count == 0 && t.Finishes == 0, "stationary hold");
            t.R.Frame(3, x + sign * 11, 50, 980);
            t.R.Frame(3, x + sign * 11, 50, 990);
            t.R.Frame(3, x + sign * 11, 39, 1070);
            t.R.Frame(3, x + sign * 11, 51, 1160);
            t.R.Frame(3, x - sign, 51, 1250);
            t.R.Frame(2, 15, 25, 1280);
            t.R.Frame(1, 85, 10, 1300);
            Check(t.Finishes == 0, "no commit while contacts remain");
            t.Lift(1320);
            Check(string.Join(",", t.Moves) == sign + ":0,0:-1,0:1," + (-sign) + ":0",
                "follow both axes and reverse after " + g + " (" + string.Join(",", t.Moves) + ")");
        }

        static void Overview()
        {
            var t = new Trace(Gesture.Up3, Operation.RestoreOrView);
            t.R.Frame(3, 50, 40, 40);
            t.R.Frame(3, 50, 28, 240);
            t.R.Frame(3, 50, 14, 320);
            Check(t.Entries == 1 && t.Moves.Count == 0, "long upward swipe must keep initial selection");
            t.R.Frame(3, 61, 14, 390);
            t.R.Frame(3, 61, 25, 450);
            t.Lift(500);
            Check(string.Join(",", t.Moves) == "1:0,0:1", "vertical navigation after horizontal step");
        }

        static void Cancellation()
        {
            for (int reason = 0; reason < 4; reason++)
            {
                var t = new Trace(Gesture.Right3, Operation.NextApp);
                t.R.Frame(3, 60, 50, 40);
                t.R.Frame(3, 60, 50, 250);
                t.R.Frame(3, 60, 61, 319);
                if (reason == 0) t.R.Reset();
                if (reason == 1) t.R.Expire(1000);
                if (reason >= 2)
                {
                    t.R.Frame(reason == 2 ? -1 : 4, 65, 41, 320);
                    t.R.Frame(3, 25, 10, 360);
                }
                t.Lift(reason == 1 ? 1010 : 410, true);
                Check(string.Join(",", t.Moves) == "0:1", "no movement after cancellation");
            }
        }

        static void Bindings()
        {
            var t = new Trace(Gesture.Right3, Operation.PrevApp);
            t.Settings.Bindings["Right3"] = "PrevApp";
            t.R.Frame(3, 60, 50, 30);
            t.R.Frame(3, 60, 50, 210);
            t.R.Frame(3, 81, 50, 300);
            t.R.Frame(3, 81, 61, 380);
            t.Lift(420);
            Check(string.Join(",", t.Moves) == "-1:0,0:1", "inverted direction only affects columns");

            t = new Trace(Gesture.Right3, Operation.NextApp);
            t.Settings.RustySwitcher = false;
            t.R.Frame(3, 60, 50, 50);
            t.R.Frame(3, 70, 50, 280);
            t.R.Frame(0, 0, 0, 320);
            Check(t.Entries == 0 && t.Finishes == 1 && string.Join(",", t.Previews) == "1,1",
                "disabled grid keeps original preview");

            t = new Trace(Gesture.Right4, Operation.Windows);
            t.R.Frame(4, 50, 50, 10);
            t.R.Frame(4, 65, 50, 30);
            t.R.Frame(4, 80, 35, 250);
            t.R.Frame(0, 0, 0, 330);
            Check(t.Entries == 0 && t.Finishes == 1 && string.Join(",", t.Previews) == "0",
                "four-finger desktop gesture stays outside grid");
        }

        static void SlowPanel(int sign)
        {
            var t=new Trace(sign>0 ? Gesture.Right3 : Gesture.Left3,sign>0 ? Operation.NextApp : Operation.PrevApp);
            bool ready=false;
            t.R.GridReady=()=>ready;
            t.R.Frame(3,50+sign*2.9,50,20);
            t.R.Frame(3,50+sign*3,52,24);
            Check(t.Entries==0,"below 3 mm or uncertain diagonal");
            t.R.Frame(3,50+sign*3,50,32);
            Check(t.Entries==1,"open at 3 mm");
            t.R.Frame(3,50+sign*35,50,220);
            t.R.Frame(3,50+sign*43,50,480);
            ready=true;
            t.R.Frame(3,50+sign*45,50,490);
            t.R.Frame(3,50+sign*45,50,680);
            Check(t.Moves.Count==0,"late panel must not replay accumulated distance");
            t.R.Frame(3,50+sign*22,51,820);
            t.R.Frame(3,50+sign*22,51,940);
            t.Lift(975);
            Check(t.Moves.Count==1 && t.Moves[0]==(-sign)+":0","one deliberate reversal");
        }

        static void ContactFlicker()
        {
            var t=new Trace(Gesture.Right3,Operation.NextApp);
            t.R.Frame(2,5,0,20);
            t.R.Frame(3,72,18,30);
            t.R.Frame(3,76,18,50);
            t.R.Frame(3,76,18,190);
            t.R.Frame(2,10,20,240);
            t.R.Frame(3,60,15,265);
            t.R.Frame(3,60,15,360);
            Check(t.Moves.Count==0,"finger loss should not cause jump");
            t.R.Frame(3,70,15,460);
            t.Lift(500);
            Check(string.Join(",",t.Moves)=="1:0","recover after brief gap");
        }
        static void Boundaries()
        {
            var grid=PanelGrid.Fit(2432,448,192,5,true);
            Check(grid!=null && grid.Columns==5 && grid.Rows==1 && grid.Index==1,"single row at 200% DPI");
            Check(!grid.Move(0,-1) && !grid.Move(0,1) && grid.Index==1,"stay on a single row");
            grid=PanelGrid.Fit(980,600,96,10,true);
            Check(grid!=null && grid.Columns==4 && grid.Rows==3,"4+4+2 native grid");
            Check(grid.Move(1,0) && grid.Move(1,0) && grid.Index==3,"last column");
            Check(!grid.Move(0,-1) && grid.Index==3,"top edge");
            Check(grid.Move(0,1) && grid.Index==7 && grid.Move(0,1) && grid.Index==9,"short last row");
            for(int i=0;i<32;i++) Check(!grid.Move(0,1) && grid.Index==9,"bottom edge");
            Check(grid.Move(0,-1) && grid.Index==5 && grid.Move(0,-1) && grid.Index==1,"reverse after bottom");
            for(int i=0;i<32;i++) Check(!grid.Move(0,-1) && grid.Index==1,"top edge after reversal");
            Check(grid.Move(-1,0) && grid.Move(-1,0) && grid.Index==9 && !grid.Move(0,1),"horizontal wrap still tracks row");
            Check(grid.Move(1,0) && grid.Index==0 && !grid.Move(0,-1),"horizontal wrap back");
            grid=PanelGrid.Fit(1458,798,192,8,false);
            Check(grid==null,"unexpected panel geometry");
            grid=PanelGrid.Fit(1134,702,144,10,false);
            Check(grid!=null && grid.Columns==4 && grid.Rows==3 && grid.Index==0,"scaled cards, 150% without foreground card");
            Check(PanelGrid.CardCount("test; 11 cards, 8 live pictures\ntest; 7 cards, 3 live pictures")==7,"latest card count");
            Check(PanelGrid.CardCount("cards, ")==0 && PanelGrid.CardCount("x; -1 cards, ")==0,"bad counts");
        }

        static void CardCountFallback()
        {
            int calls = 0;
            Func<int> windowCount = () => { calls++; return 10; };
            const string valid = "test; 9 cards, 8 live pictures\r\n";
            var grid = PanelGrid.Resolve(980, 600, 96, false, valid, windowCount);
            Check(calls == 0 && grid != null && grid.Move(-1, 0) && grid.Index == 8, "prefer matching log");

            foreach (string log in new[] {
                null, "", "test; ? cards, ", valid + "new format", "test; 9\n cards, 3 live pictures",
                "test; 13 cards, 0 live pictures"
            })
            {
                calls = 0;
                grid = PanelGrid.Resolve(1134, 702, 144, false, log, windowCount);
                Check(calls == 1 && grid != null && grid.Move(-1, 0) && grid.Index == 9, "window count fallback");
            }
            Check(PanelGrid.Resolve(980, 600, 96, false, null, () => 8) == null, "unknown grid stays unavailable");
        }

        static void CommitSelection()
        {
            var items=new List<AppWindow>();
            for(int i=1;i<=10;i++) items.Add(new AppWindow { Handle=new IntPtr(i) });
            var grid=PanelGrid.Fit(980,600,96,items.Count,true);
            var origin=items[0].Handle;
            Check(RfSwitcher.Candidate(grid,items,origin)==items[1],"retry starts on the previous app");
            grid.Move(-1,0);
            Check(RfSwitcher.Candidate(grid,items,origin)==null,"selecting the current app is intentional");
            grid.Move(0,1);
            grid.Move(0,1);
            grid.Move(1,0);
            Check(RfSwitcher.Candidate(grid,items,origin)==items[9],"retry follows the last row");
            items.RemoveAt(1);
            Check(RfSwitcher.Candidate(grid,items,origin)==null,"never guess a mismatched card");
        }

        // Shared with the Rust port. Run the actual 1.6.2 recognizer and grid together.
        static void SwitcherTraces()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "tests", "switcher.json");
            var data = JsonObject.Parse(File.ReadAllText(path));
            var layout = data.GetNamedObject("layout");
            var items = new List<AppWindow>();
            for (int i = 0; i < layout.GetNamedNumber("cards"); ++i)
                items.Add(new AppWindow { Handle = new IntPtr(i + 1) });

            foreach (var entry in data.GetNamedArray("cases"))
            {
                var test = entry.GetObject();
                string name = test.GetNamedString("name");
                var grid = PanelGrid.Fit((int)layout.GetNamedNumber("width"), (int)layout.GetNamedNumber("height"),
                    (uint)layout.GetNamedNumber("dpi"), items.Count, layout.GetNamedBoolean("frontListed"));
                var r = new Recognizer(new Config());
                int contacts = 0, entries = 0, finishes = 0, cancels = 0;
                long ms = 0;
                string keys = "";
                var commit = test.GetNamedValue("commit");
                bool cancelled = commit.ValueType == JsonValueType.Null;
                r.EnterGrid = (gesture, op) => { entries++; return true; };
                r.GridReady = () => ms >= test.GetNamedNumber("readyMs");
                r.MoveGrid = (dx, dy) => {
                    if (grid.Move(dx, dy)) keys += dx < 0 ? "L" : dx > 0 ? "R" : dy < 0 ? "U" : "D";
                };
                r.Cancelled = () => cancels++;
                r.Finish = (gesture, op) => {
                    finishes++;
                    Check(contacts == 0 && !cancelled, name + ": unexpected commit at " + ms);
                    int index = (int)commit.GetNumber();
                    Check(grid.Index == index, name + ": wrong final selection");
                    Check(RfSwitcher.Candidate(grid, items, items[0].Handle) == (index == 0 ? null : items[index]),
                        name + ": wrong focus retry");
                };
                foreach (var value in test.GetNamedArray("frames"))
                {
                    var frame = value.GetArray();
                    ms = (long)frame.GetNumberAt(0);
                    contacts = (int)frame.GetNumberAt(1);
                    r.Frame(contacts, frame.GetNumberAt(2), frame.GetNumberAt(3), ms);
                    Check(grid.Index == frame.GetNumberAt(4), name + ": selection at " + ms);
                }
                Check(entries == 1 && finishes == (cancelled ? 0 : 1) && cancels == (cancelled ? 1 : 0),
                    name + ": incomplete or repeated session");
                Check(keys == test.GetNamedString("keys"), name + ": arrow sequence " + keys);
            }
        }

        static void FlickTiming()
        {
            foreach(var sign in new[]{-1,1}) {
                var g=sign>0 ? Gesture.Right3 : Gesture.Left3;
                var op=sign>0 ? Operation.NextApp : Operation.PrevApp;
                foreach(int delay in new[]{0,35,160}){
                    var flick=new Trace(g,op);
                    flick.Settings.PanelDelay=delay;
                    flick.R.Frame(3,50+sign*4,50,20);
                    Check(flick.Entries==1 && flick.R.PanelDelay==(delay==35 ? 120 : delay),"fast swipe deadline");
                    flick.R.Frame(2,30,15,48);
                    flick.R.Frame(1,15,30,70);
                    flick.Lift(92);
                    Check(flick.Moves.Count==0,"fast lift cannot step");
                    var drag=new Trace(g,op);
                    drag.Settings.PanelDelay=delay;
                    drag.R.Frame(3,50+sign*3,50,32);
                    Check(drag.Entries==1 && drag.R.PanelDelay==delay,"ordinary drag keeps its delay");
                    drag.Lift(121);
                }
            }
        }
        public static void Run()
        {
            FlickTiming();
            Boundaries();
            CardCountFallback();
            CommitSelection();
            SwitcherTraces();
            SlowPanel(1); SlowPanel(-1);
            ContactFlicker();
            Horizontal(1);
            Horizontal(-1);
            Overview();
            Cancellation();
            Bindings();

            var fallback = new Trace(Gesture.Right3, Operation.NextApp, false);
            fallback.R.Frame(3, 60, 50, 35);
            fallback.R.Frame(3, 70, 50, 260);
            fallback.R.Frame(3, 70, 30, 300);
            fallback.R.Frame(0, 0, 0, 330);
            Check(fallback.Entries == 1 && fallback.Finishes == 1 && fallback.Cancels == 0 &&
                string.Join(",", fallback.Previews) == "1,1", "declined grid keeps horizontal app switching");
        }

#if GRID_TEST_MAIN
        static void Main()
        {
            Run();
            Console.WriteLine("Grid tests passed.");
        }
#endif
    }
}
