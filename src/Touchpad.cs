// Raw Input / Precision Touchpad. Adapted from SumirSeth/touch
// crates/engine/src/platform.rs (MIT, see TOUCH-LICENSE.txt).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace RustyGestures
{
    // Register nonexclusive touchpad input on the UI thread.
    internal sealed partial class Touchpad : NativeWindow, IDisposable
    {
        const uint GetInput = 0x10000003, Preparsed = 0x20000005, DeviceName = 0x20000007;
        const uint DeviceInfo = 0x2000000b, Hid = 2, Error = uint.MaxValue;
        const ushort Digitizer = 13, Pad = 5, Finger = 0x22, Desktop = 1;
        const int HidSuccess = 0x110000, MaxBytes = 1024 * 1024;
        static readonly int Header = 8 + 2 * IntPtr.Size;
        readonly Action<int, double, double> frame;
        readonly Action<string> status;
        readonly Dictionary<IntPtr, Device> devices = new Dictionary<IntPtr, Device>();
        byte[] buffer = new byte[512];
        Device current;
        bool registered;

        public Touchpad(Action<int, double, double> frame, Action<string> status)
        {
            if (frame == null || status == null) throw new ArgumentNullException();
            this.frame = frame;
            this.status = status;
        }

        static bool Register(uint flags, IntPtr target)
        {
            Registration r = new Registration { Page = Digitizer, Usage = Pad, Flags = flags, Target = target };
            return RegisterRawInputDevices(ref r, 1, Marshal.SizeOf(typeof(Registration)));
        }

        public void Start()
        {
            if (registered) return;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
            try
            {
                registered = Register(0x100 | 0x2000, Handle); // INPUTSINK | DEVNOTIFY
                if (!registered) throw new Win32Exception(Marshal.GetLastWin32Error());
                status("Ожидание Precision Touchpad");
                int stride = Marshal.SizeOf(typeof(Entry));
                uint n = 0;
                if (GetRawInputDeviceList(null, ref n, stride) == Error || n == 0 || n > 16384) return;
                Entry[] list = new Entry[n];
                uint found = GetRawInputDeviceList(list, ref n, stride);
                if (found > list.Length) return; // Includes UINT_MAX. WM_INPUT can still discover a device.
                for (int i = 0; i < found; i++)
                    if (list[i].Type == Hid) Find(list[i].Handle);
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            if (registered) Register(1, IntPtr.Zero); // RIDEV_REMOVE
            registered = false;
            if (Handle != IntPtr.Zero) DestroyHandle();
            current = null;
            devices.Clear();
        }

        Device Find(IntPtr handle)
        {
            Device d;
            if (devices.TryGetValue(handle, out d)) return d;
            byte[] info = new byte[32]; // RID_DEVICE_INFO, union starts at 8
            uint size = (uint)info.Length;
            info[0] = (byte)size;
            if (GetRawInputDeviceInfoW(handle, DeviceInfo, info, ref size) == Error ||
                BitConverter.ToUInt32(info, 4) != Hid || BitConverter.ToUInt16(info, 20) != Digitizer ||
                BitConverter.ToUInt16(info, 22) != Pad) return null;
            byte[] name = new byte[2048];
            size = (uint)name.Length / 2; // number of UTF-16 characters for RIDI_DEVICENAME
            if (GetRawInputDeviceInfoW(handle, DeviceName, name, ref size) != Error &&
                Encoding.Unicode.GetString(name).StartsWith(@"\\?\Microsoft HID RID", StringComparison.OrdinalIgnoreCase))
            {
                devices[handle] = null; // system's synthetic duplicate
                return null;
            }
            try
            {
                d = new Device(handle, frame);
                status(d.Description);
            }
            catch (InvalidDataException ex)
            {
                status("Ошибка тачпада. " + ex.Message);
                d = null;
            }
            devices[handle] = d;
            return d;
        }

        protected override void WndProc(ref Message m)
        {
            try
            {
                if (registered && m.Msg == 0xff) ReadPacket(m.LParam); // WM_INPUT
                if (registered && m.Msg == 0xfe) // WM_INPUT_DEVICE_CHANGE
                {
                    if (m.WParam == new IntPtr(1)) Find(m.LParam);
                    else
                    {
                        Device d;
                        if (devices.TryGetValue(m.LParam, out d) && devices.Remove(m.LParam) && d != null)
                        {
                            if (d == current) { current = null; frame(-1, 0, 0); }
                            string description = "Тачпад отключён";
                            foreach (Device other in devices.Values)
                                if (other != null) description = other.Description;
                            status(description);
                        }
                    }
                }
            }
            finally { base.WndProc(ref m); } // DefWindowProc must run for foreground WM_INPUT.
        }

        internal static bool ValidPacket(int bytes, int stride, int count)
        {
            return stride > 0 && count > 0 && bytes >= Header + 8 && count <= (bytes - Header - 8) / stride;
        }

        void ReadPacket(IntPtr raw)
        {
            uint size = 0;
            if (GetRawInputData(raw, GetInput, null, ref size, Header) == Error ||
                size < Header + 8 || size > MaxBytes) return;
            if (buffer.Length < size) buffer = new byte[size];
            uint read = GetRawInputData(raw, GetInput, buffer, ref size, Header);
            if (read > buffer.Length || read < Header + 8 || BitConverter.ToUInt32(buffer, 0) != Hid) return;
            IntPtr handle = IntPtr.Size == 8
                ? new IntPtr(BitConverter.ToInt64(buffer, 8)) : new IntPtr(BitConverter.ToInt32(buffer, 8));
            int stride = BitConverter.ToInt32(buffer, Header);
            int count = BitConverter.ToInt32(buffer, Header + 4);
            if (!ValidPacket((int)read, stride, count)) return;
            Device d = Find(handle);
            if (d == null) return;
            if (current != d)
            {
                if (current != null) { current.Frames.Reset(); frame(-1, 0, 0); }
                current = d;
            }
            for (int i = 0; i < count; i++)
                d.Report(buffer, Header + 8 + stride * i, stride);
        }

        // Combine parallel or hybrid packets. "Contact count" includes lifted
        // fingers, so discard those *after* consuming their slots. A zero count
        // continues a hybrid frame until every declared contact has been read.
        internal sealed class Assembler
        {
            readonly Action<int, double, double> emit;
            readonly uint[] ids = new uint[32], previous = new uint[32];
            readonly double[] posX = new double[32], posY = new double[32];
            readonly double[] startX = new double[32], startY = new double[32];
            int left, down, lastCount, started;
            double x, y, originX, originY, maxDistance;
            bool cancel;

            internal Assembler(Action<int, double, double> emit) { this.emit = emit; }
            internal bool More { get { return left > 0; } }
            internal void Reset() { left = down = lastCount = 0; }

            internal bool Begin(uint total, bool click, int now)
            {
                if (total > ids.Length || (total == 0 && More && unchecked((uint)(now - started)) > 150))
                {
                    Reset();
                    emit(-1, 0, 0);
                    return false;
                }
                if (total > 0 || !More)
                {
                // Match Recognizer.Expire after a missed lift.
                    if (unchecked((uint)(now - started)) > 650) lastCount = 0;
                    left = (int)total;
                    started = now;
                    down = 0;
                    x = y = 0;
                    cancel = false;
                }
                cancel |= click;
                if (!More) Finish(); // standalone button or empty frame
                return More;
            }

            internal void Slot(bool tip, bool valid, uint id, double mmX, double mmY)
            {
                if (!More) return;
                cancel |= !valid;
                if (tip && valid)
                {
                    if (Array.IndexOf(ids, id, 0, down) >= 0) cancel = true;
                    posX[down] = mmX;
                    posY[down] = mmY;
                    ids[down++] = id;
                    x += mmX;
                    y += mmY;
                }
                if (--left == 0) Finish();
            }

            void Finish()
            {
                // Reordered slots are harmless. Replacing one finger can move
                // a three-finger centroid by a swipe's length in one frame.
                if (down >= 3 && down == lastCount)
                {
                    double tx=x/down-originX, ty=y/down-originY;
                    // Keep the swipe tolerance on reversal. Tightening it near
                    // the start position can cancel a selection mid-gesture.
                    maxDistance = Math.Max(maxDistance, Math.Sqrt(tx*tx + ty*ty));
                    double limit = Math.Min(12, 3.5 + 0.30 * maxDistance);
                    for (int i = 0; i < down; i++)
                    {
                        int original = Array.IndexOf(previous, ids[i], 0, lastCount);
                        if (original < 0) { cancel = true; break; }
                        // A pinch or twist can leave the centroid almost motionless.
                        double dx = posX[i]-x/down-startX[original];
                        double dy = posY[i]-y/down-startY[original];
                        if (dx*dx + dy*dy > limit*limit) cancel = true;
                    }
                }
                else if (down >= 3)
                {
                    maxDistance = 0;
                    originX=x/down; originY=y/down;
                    Array.Copy(ids, previous, down);
                    for (int i=0; i<down; i++)
                    {
                        startX[i]=posX[i]-x/down;
                        startY[i]=posY[i]-y/down;
                    }
                }
                lastCount = cancel ? 0 : down;
                if (cancel) emit(-1, 0, 0);
                else if (down == 0) emit(0, 0, 0);
                else emit(down, x / down, y / down);
            }
        }

        internal partial struct Axis
        {
            public readonly double Length;
            public readonly bool Estimated;
            readonly double scale;
            readonly int min, max, bits;

            internal Axis(Cap c, double fallback)
            {
                min = c.Min; max = c.Max; bits = c.Bits;
                if (max <= min || bits < 1 || bits > 32)
                    throw new InvalidDataException("Неверный диапазон координат HID.");
                int exponent = (int)(c.Exponent & 15);
                if (exponent > 7) exponent -= 16;
                double unit = (c.Units & 15) == 3 ? 25.4 : 10; // inches or cm
                double mm = ((double)c.PhysicalMax - c.PhysicalMin) * Math.Pow(10, exponent) * unit;
                Estimated = mm < 15 || mm > 350;
                Length = Estimated ? fallback : mm;
                scale = Length / ((double)max - min);
            }

            internal bool Convert(uint raw, out double mm)
            {
                int value = unchecked((int)raw);
                if (min < 0) value = (value << (32 - bits)) >> (32 - bits);
                mm = ((double)value - min) * scale;
                return value >= min && value <= max;
            }
        }

        sealed partial class Device
        {
            sealed class Contact
            {
                public ushort Link;
                public byte ReportId;
                public Axis X, Y;
                public bool Confidence;
            }

            readonly byte[] prep, report;
            readonly ushort[] usages = new ushort[64];
            readonly List<Contact> contacts = new List<Contact>();
            internal readonly string Description;
            internal readonly Assembler Frames;

            internal Device(IntPtr handle, Action<int, double, double> frame)
            {
                Frames = new Assembler(frame);
                uint n = 0;
                if (GetRawInputDeviceInfoW(handle, Preparsed, null, ref n) == Error || n == 0 || n > MaxBytes)
                    throw new InvalidDataException("Нет описания HID.");
                prep = new byte[n];
                Caps caps;
                if (GetRawInputDeviceInfoW(handle, Preparsed, prep, ref n) == Error ||
                    HidP_GetCaps(prep, out caps) != HidSuccess || caps.InputLength == 0)
                    throw new InvalidDataException("Не удалось прочесть описание HID.");
                report = new byte[caps.InputLength];
                Cap[] values = new Cap[caps.Values], buttons = new Cap[caps.Buttons];
                if (HidP_GetValueCaps(0, values, ref caps.Values, prep) != HidSuccess ||
                    HidP_GetButtonCaps(0, buttons, ref caps.Buttons, prep) != HidSuccess)
                    throw new InvalidDataException("Нет сведений о контактах HID.");

                bool labelled = Array.Exists(values, c => c.Has(Desktop, 0x30) && c.IsFinger);
                foreach (Cap x in values)
                {
                    if (!x.Has(Desktop, 0x30) || (labelled && !x.IsFinger)) continue;
                    if (contacts.Exists(c => c.Link == x.Link && c.ReportId == x.ReportId)) continue;
                    Cap y = Array.Find(values, c => c.SameLink(x) && c.Has(Desktop, 0x31));
                    if (y.Bits == 0 || !Array.Exists(buttons, c => c.SameLink(x) && c.Has(Digitizer, 0x42))) continue;
                    contacts.Add(new Contact {
                        Link = x.Link, ReportId = x.ReportId,
                        X = new Axis(x, 110), Y = new Axis(y, 65),
                        Confidence = Array.Exists(buttons, c => c.SameLink(x) && c.Has(Digitizer, 0x47))
                    });
                }
                if (contacts.Count == 0 || !Array.Exists(values, c => c.Has(Digitizer, 0x54)))
                    throw new InvalidDataException("Устройство не передаёт стандартные контакты Precision Touchpad.");
                contacts.Sort((a, b) => a.Link.CompareTo(b.Link));
                Contact first = contacts[0];
                Description = String.Format("Precision Touchpad  {0}{1:0} × {2:0} мм",
                    first.X.Estimated || first.Y.Estimated ? "≈" : "", first.X.Length, first.Y.Length);
            }

            bool Value(ushort page, ushort link, ushort usage, out uint value)
            {
                return HidP_GetUsageValue(0, page, link, usage, out value, prep, report, report.Length) == HidSuccess;
            }

            int Buttons(ushort page, ushort link)
            {
                int n = usages.Length;
                Array.Clear(usages, 0, n);
                return HidP_GetUsages(0, page, link, usages, ref n, prep, report, report.Length) == HidSuccess ? n : -1;
            }

            internal void Report(byte[] bytes, int offset, int length)
            {
                if (length > report.Length) return;
                Buffer.BlockCopy(bytes, offset, report, 0, length);
                if (length < report.Length) Array.Clear(report, length, report.Length - length);
                uint total;
                if (!Value(Digitizer, 0, 0x54, out total)) return; // unrelated report ID
                if (!Frames.Begin(total, Buttons(9, 0) > 0, Environment.TickCount)) return;
                foreach (Contact c in contacts)
                {
                    if (!Frames.More) break;
                    if (c.ReportId != report[0]) continue;
                    int n = Buttons(Digitizer, c.Link);
                    bool tip = n > 0 && Array.IndexOf(usages, (ushort)0x42, 0, n) >= 0;
                    bool valid = n >= 0;
                    double x = 0, y = 0;
                    uint id = 0, rx, ry;
                    if (tip)
                    {
                        valid = (!c.Confidence || Array.IndexOf(usages, (ushort)0x47, 0, n) >= 0)
                            && Value(Digitizer, c.Link, 0x51, out id)
                            && Value(Desktop, c.Link, 0x30, out rx) && c.X.Convert(rx, out x)
                            && Value(Desktop, c.Link, 0x31, out ry) && c.Y.Convert(ry, out y);
                    }
                    Frames.Slot(tip, valid, id, x, y);
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Registration { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        struct Entry { public IntPtr Handle; public uint Type; }
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        internal struct Caps
        {
            [FieldOffset(4)] internal ushort InputLength;
            [FieldOffset(46)] internal ushort Buttons;
            [FieldOffset(48)] internal ushort Values;
        }
        // HIDP_VALUE_CAPS and HIDP_BUTTON_CAPS have the same size, link and
        // usage offsets. Read axis fields (18..55) only for HIDP_VALUE_CAPS.
        [StructLayout(LayoutKind.Explicit, Size = 72)]
        internal struct Cap
        {
            [FieldOffset(0)] internal ushort Page;
            [FieldOffset(2)] internal byte ReportId;
            [FieldOffset(6)] internal ushort Link;
            [FieldOffset(8)] internal ushort LinkUsage;
            [FieldOffset(10)] internal ushort LinkPage;
            [FieldOffset(12)] internal byte Range;
            [FieldOffset(18)] internal ushort Bits;
            [FieldOffset(32)] internal uint Exponent;
            [FieldOffset(36)] internal uint Units;
            [FieldOffset(40)] internal int Min;
            [FieldOffset(44)] internal int Max;
            [FieldOffset(48)] internal int PhysicalMin;
            [FieldOffset(52)] internal int PhysicalMax;
            [FieldOffset(56)] internal ushort Usage;
            [FieldOffset(58)] internal ushort End;
            internal bool IsFinger { get { return LinkPage == Digitizer && LinkUsage == Finger; } }
            internal bool SameLink(Cap c) { return Link == c.Link && ReportId == c.ReportId; }
            internal bool Has(ushort page, ushort usage)
            {
                return Page == page && (Range == 0 ? usage == Usage : (usage >= Usage && usage <= End));
            }
        }
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(ref Registration r, uint n, int stride);
        [DllImport("user32.dll")]
        static extern uint GetRawInputDeviceList([Out] Entry[] list, ref uint count, int stride);
        [DllImport("user32.dll")]
        static extern uint GetRawInputDeviceInfoW(IntPtr device, uint cmd, [In, Out] byte[] info, ref uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr raw, uint cmd, [Out] byte[] data, ref uint size, int header);
        [DllImport("hid.dll")]
        static extern int HidP_GetCaps(byte[] pp, out Caps caps);
        [DllImport("hid.dll")]
        static extern int HidP_GetValueCaps(int type, [Out] Cap[] values, ref ushort count, byte[] pp);
        [DllImport("hid.dll")]
        static extern int HidP_GetButtonCaps(int type, [Out] Cap[] buttons, ref ushort count, byte[] pp);
        [DllImport("hid.dll")]
        static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage,
            out uint value, byte[] pp, byte[] report, int length);
        [DllImport("hid.dll")]
        static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] usages,
            ref int n, byte[] pp, byte[] report, int length);
    }
}
