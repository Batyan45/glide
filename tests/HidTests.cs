using System;
using System.Runtime.InteropServices;

namespace RustyGestures
{
    internal static class HidTests
    {
        static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("HID: " + name);
        }

        public static void Run()
        {
            Check(Marshal.SizeOf(typeof(Touchpad.Caps)) == 64, "HIDP_CAPS size");
            Check(Marshal.SizeOf(typeof(Touchpad.Cap)) == 72, "HIDP_VALUE_CAPS size");
            int header = 16 + 2 * IntPtr.Size;
            Check(Touchpad.ValidPacket(header + 80, 20, 4), "batched reports");
            Check(!Touchpad.ValidPacket(header + 79, 20, 4), "truncated last report");
            Check(!Touchpad.ValidPacket(header + 20, int.MaxValue, int.MaxValue), "integer overflow");
            Check(!Touchpad.ValidPacket(header, 0, 1), "zero stride");
            Touchpad.Cap cap = new Touchpad.Cap {
                Page = 1, LinkPage = 13, LinkUsage = 0x22, Range = 1, Usage = 48, End = 49,
                Bits = 16, Min = 1, Max = 4001, PhysicalMax = 1200, Exponent = 14, Units = 0x11
            };
            Check(cap.IsFinger && cap.Has(1, 49) && !cap.Has(1, 50), "usage range");
            double mm;
            Touchpad.Axis axis = new Touchpad.Axis(cap, 110);
            Check(axis.Convert(2001, out mm) && Math.Abs(mm - 60) < 0.001, "exponent, cm, minimum");
            Check(!axis.Convert(0, out mm) && !axis.Convert(4002, out mm), "out of bounds");
            cap.PhysicalMax = 500; cap.Units = 0x13;
            axis = new Touchpad.Axis(cap, 110);
            Check(axis.Convert(4001, out mm) && Math.Abs(mm - 127) < 0.001, "inches");
            cap.PhysicalMax = 0; cap.Min = -1024; cap.Max = 1024; cap.Bits = 12;
            axis = new Touchpad.Axis(cap, 100);
            Check(axis.Estimated && axis.Convert(3584, out mm) && mm == 25, "signed axis and fallback");

            int frames = 0, count = 0;
            double cx = -1, cy = -1;
            Touchpad.Assembler a = new Touchpad.Assembler((n, x, y) => { frames++; count = n; cx = x; cy = y; });
            a.Begin(4, false, 0);
            a.Slot(true, true, 1, 6, 9);
            a.Slot(true, true, 2, 15, 21);
            Check(a.More && frames == 0, "partial frame");
            a.Begin(0, false, 2);
            a.Slot(false, true, 0, 0, 0);
            a.Slot(true, true, 3, 9, 15);
            a.Slot(true, true, 4, 88, 88);
            Check(!a.More && frames == 1 && count == 3 && cx == 10 && cy == 15, "hybrid, lifted slot, padding");
            a.Begin(3, false, 10);
            for (uint i = 3; i > 0; i--) a.Slot(true, true, i, 12, 30);
            Check(count == 3 && frames == 2, "parallel, reordered slots");
            a.Begin(3, false, 15);
            for (uint i = 2; i <= 4; i++) a.Slot(true, true, i, 30, 30);
            Check(count == -1, "cancel identity discontinuity");
            a.Begin(3, false, 20);
            for (int i = 0; i < 3; i++) a.Slot(false, true, 0, 0, 0);
            Check(count == 0 && cx == 0 && cy == 0, "all contacts lifted");
            a.Begin(2, false, 24);
            a.Slot(true, true, 1, 10, 12);
            a.Slot(true, false, 2, 60, 30);
            Check(count == -1, "cancel palm");
            a.Begin(3, false, 30);
            a.Slot(true, true, 7, 5, 7);
            a.Begin(1, false, 36);
            a.Slot(true, true, 7, 8, 10);
            Check(count == 1 && cx == 8 && cy == 10, "new frame supersedes partial");
            a.Begin(2, false, 50);
            a.Slot(true, true, 2, 1, 2);
            a.Begin(0, true, 51);
            a.Slot(true, true, 1, 3, 4);
            Check(count == -1, "click in continuation cancels gesture");
            Check(!a.Begin(0, false, 52) && count == 0, "empty frame");
            a.Begin(2, false, 55);
            Check(!a.Begin(0, false, 300) && count == -1, "late continuation");
            Check(!a.Begin(uint.MaxValue, false, 350) && !a.More, "invalid count");
            a.Begin(3,false,400);
            for (uint i=1; i<=3; i++) a.Slot(true,true,i,20*i,30);
            a.Begin(3,false,410);
            for (uint i=3; i>=1; i--) a.Slot(true,true,i,10+20*i,44);
            Check(count==3 && cx==50 && cy==44, "translation and reordered reports");
            a.Begin(3,false,420);
            for (uint i=1; i<=3; i++) a.Slot(true,true,i,30+10*i,44);
            Check(count==-1,"symmetric pinch is not a tap");

            // Moving back through the origin after a long swipe should keep
            // the same tolerance for natural changes in finger spacing.
            a.Begin(3, false, 500);
            for (uint i = 1; i <= 3; i++) a.Slot(true, true, i, 20*i, 30);
            a.Begin(3, false, 540);
            for (uint i = 1; i <= 3; i++) a.Slot(true, true, i, 20*i+24, i == 1 ? 37 : 30);
            Check(count == 3, "fingers can spread during a swipe");
            a.Begin(3, false, 600);
            for (uint i = 1; i <= 3; i++) a.Slot(true, true, i, 20*i, i == 1 ? 37 : 30);
            Check(count == 3 && cx == 40, "reverse through origin without cancelling");
            // Simulate a lost lift followed by new contacts. The timeout is
            // measured from the most recent report, not the start of a swipe.
            a.Begin(3, false, 1251);
            for (uint i = 1; i <= 3; i++) a.Slot(true, true, i+5, 20*i, 30);
            Check(count == 3, "new contacts after missing lift");
            a.Begin(3, false, 1260);
            for (uint i = 1; i <= 3; i++) a.Slot(true, true, i+5, 20*i, i == 1 ? 37 : 30);
            Check(count == -1, "new gesture restores strict tap tolerance");
            a.Begin(3, false, int.MaxValue - 20);
            for (uint i = 1; i <= 3; i++) a.Slot(true, true, i, 20*i, 30);
            a.Begin(3, false, int.MinValue + 40);
            for (uint i = 1; i <= 3; i++) a.Slot(true, true, i+5, 20*i, 30);
            Check(count == -1, "clock wrap must not bypass identity check");
        }

#if HID_TEST_MAIN
        [STAThread]
        static void Main()
        {
            Run();
            Console.WriteLine("HID unit tests passed.");
            int contacts = -2;
            double x = 0, y = 0;
            using (Touchpad pad = new Touchpad((n, a, b) => { contacts = n; x = a; y = b; }, Console.WriteLine))
            {
                pad.Start();
                pad.Start();
                if (pad.Handle == IntPtr.Zero) throw new Exception("NativeWindow");
                pad.ProbeDescriptor((expected, cx, cy) =>
                {
                    Check(contacts == expected, "roundtrip count " + contacts + " vs " + expected);
                    Check(Math.Abs(x - cx) < 0.5 && Math.Abs(y - cy) < 0.5, "roundtrip position");
                    contacts = -2;
                });
                pad.Dispose();
                if (pad.Handle != IntPtr.Zero) throw new Exception("Dispose");
            }
            Console.WriteLine("Registration and teardown passed.");
        }
#endif
    }

#if HID_TEST_MAIN
    // HidP_Set* edits synthetic reports in memory. It never writes to a device.
    internal sealed partial class Touchpad
    {
        internal void ProbeDescriptor(Action<int, double, double> check)
        {
            foreach (Device d in devices.Values)
                if (d != null) d.CheckRoundTrip(check);
        }

        internal partial struct Axis
        {
            internal uint EncodeFraction(double fraction)
            {
                int v = (int)Math.Round(min + (max - (double)min) * fraction);
                return unchecked((uint)v) & (uint.MaxValue >> (32 - bits));
            }
        }

        sealed partial class Device
        {
            [DllImport("hid.dll")]
            static extern int HidP_InitializeReportForID(int type, byte id, byte[] pp, [Out] byte[] data, int size);
            [DllImport("hid.dll")]
            static extern int HidP_SetUsageValue(int type, ushort page, ushort link, ushort usage, uint value,
                byte[] pp, [In, Out] byte[] data, int size);
            [DllImport("hid.dll")]
            static extern int HidP_SetUsages(int type, ushort page, ushort link, ushort[] buttons,
                ref int n, byte[] pp, [In, Out] byte[] data, int size);

            static void Verify(int result)
            {
                if (result != HidSuccess) throw new Exception("HID encoder status " + result.ToString("X8"));
            }

            void MakeFrame(int total, bool tip, bool palm, double fraction)
            {
                int written = 0;
                byte[] data = new byte[report.Length];
                while (written < total)
                {
                    Verify(HidP_InitializeReportForID(0, contacts[0].ReportId, prep, data, data.Length));
                    Verify(HidP_SetUsageValue(0, Digitizer, 0, 0x54, written == 0 ? (uint)total : 0, prep, data, data.Length));
                    foreach (Contact c in contacts)
                    {
                        if (c.ReportId != contacts[0].ReportId) continue;
                        if (written == total) break;
                        if (tip)
                        {
                            ushort[] buttons = { 0x42, 0x47 };
                            int n = c.Confidence && !palm ? 2 : 1;
                            Verify(HidP_SetUsages(0, Digitizer, c.Link, buttons, ref n, prep, data, data.Length));
                        }
                        Verify(HidP_SetUsageValue(0, Digitizer, c.Link, 0x51, (uint)written, prep, data, data.Length));
                        Verify(HidP_SetUsageValue(0, Desktop, c.Link, 0x30, c.X.EncodeFraction(fraction), prep, data, data.Length));
                        Verify(HidP_SetUsageValue(0, Desktop, c.Link, 0x31, c.Y.EncodeFraction(0.4), prep, data, data.Length));
                        written++;
                    }
                    Report(data, 0, data.Length);
                }
            }

            internal void CheckRoundTrip(Action<int, double, double> check)
            {
                Contact c = contacts[0];
                foreach (int n in new[] { 3, 4 })
                {
                    foreach (double fraction in new[] { 0.25, 0.5, 0.75 })
                    {
                        MakeFrame(n, true, false, fraction);
                        check(n, c.X.Length * fraction, c.Y.Length * 0.4);
                    }
                    MakeFrame(n, false, false, 0.75);
                    check(0, 0, 0);
                }
                if (c.Confidence)
                {
                    MakeFrame(3, true, true, 0.25);
                    check(-1, 0, 0);
                }
                Console.WriteLine("HID roundtrip OK. Slots {0}, report length {1}, confidence {2}.",
                    contacts.Count, report.Length, c.Confidence);
            }
        }
    }
#endif
}
