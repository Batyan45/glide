using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RustyGestures
{
    internal sealed class Carousel : Form
    {
        readonly List<AppWindow> windows;
        readonly Color accent;
        readonly float scale;
        readonly int slots, cardWidth, cardHeight, margin, gap, header;
        readonly Dictionary<int, IntPtr> thumbnails = new Dictionary<int, IntPtr>();
        int current;

        public AppWindow Selected { get { return windows[current]; } }

        public Carousel(List<AppWindow> items, Color accent)
        {
            if (items == null || items.Count == 0) throw new ArgumentException("No windows", "items");
            windows = new List<AppWindow>(items);
            this.accent = accent.GetBrightness() < 0.35f ? ControlPaint.LightLight(accent) :
                Color.FromArgb(accent.R, accent.G, accent.B);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(25, 27, 33);
            DoubleBuffered = true;

            IntPtr active = GetForegroundWindow();
            if (active == IntPtr.Zero) active = items[0].Handle;
            Rectangle area = Screen.FromHandle(active).WorkingArea;
            uint dpi, unused;
            scale = GetDpiForMonitor(MonitorFromWindow(active, 2), 0, out dpi, out unused) == 0
                && dpi > 0 ? dpi / 96f : 1f;
            // An odd slot count keeps the selection centred.
            int room = (int)(area.Width * .92);
            slots = Math.Min(items.Count, room >= Px(920) ? 5 : room >= Px(520) ? 3 : 1);
            margin = Px(14);
            gap = Px(9);
            header = Px(44);
            cardWidth = Math.Max(Px(96), Math.Min(Px(218), (room - 2 * margin - (slots - 1) * gap) / slots));
            cardHeight = Math.Max(Px(74), Math.Min(cardWidth * 9 / 16 + Px(35), area.Height / 3));
            ClientSize = new Size(2 * margin + slots * cardWidth + (slots - 1) * gap,
                                  header + cardHeight + margin);
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        }

        int Px(float value) { return Math.Max(1, (int)Math.Round(value * scale)); }
        int Wrap(long index) { return (int)((index % windows.Count + windows.Count) % windows.Count); }
        int IndexAt(int slot) { return slots == windows.Count ? slot : Wrap(current + slot - slots / 2); }

        public void Step(int delta)
        {
            int next = Wrap((long)current + delta);
            if (current == next) return;
            current = next;
            if (!IsHandleCreated) return;
            UpdatePreviews();
            Invalidate();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                // Form.TopMost's SetWindowPos can activate the form on creation.
                p.ExStyle |= 0x08000000 | 0x80 | 0x8; // NOACTIVATE | TOOLWINDOW | TOPMOST
                return p;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int rounded = 2;
            DwmSetWindowAttribute(Handle, 33, ref rounded, 4); // Windows 11, ignored on Windows 10
            UpdatePreviews();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleasePreviews();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleasePreviews();
            base.Dispose(disposing);
        }

        void ReleasePreviews()
        {
            foreach (IntPtr thumb in thumbnails.Values) DwmUnregisterThumbnail(thumb);
            thumbnails.Clear();
        }

        Rectangle Card(int slot)
        {
            return new Rectangle(margin + slot * (cardWidth + gap), header, cardWidth, cardHeight);
        }

        Rectangle Preview(int slot)
        {
            Rectangle r = Card(slot);
            r.Inflate(-Px(8), -Px(8));
            r.Height -= Px(24);
            return r;
        }

        void UpdatePreviews()
        {
            var stale = new List<int>(thumbnails.Keys);
            for (int slot = 0; slot < slots; ++slot)
            {
                int index = IndexAt(slot);
                IntPtr thumb;
                if (!thumbnails.TryGetValue(index, out thumb))
                {
                    IntPtr source = windows[index].Handle;
                    if (source == IntPtr.Zero || DwmRegisterThumbnail(Handle, source, out thumb) != 0) continue;
                    thumbnails.Add(index, thumb);
                    stale.Add(index);
                }
                Size size;
                if (DwmQueryThumbnailSourceSize(thumb, out size) != 0 || size.Width < 1 || size.Height < 1) continue;
                Rectangle box = Preview(slot);
                double fit = Math.Min((double)box.Width / size.Width, (double)box.Height / size.Height);
                int w = Math.Max(1, (int)Math.Round(size.Width * fit));
                int h = Math.Max(1, (int)Math.Round(size.Height * fit));
                int x = box.X + (box.Width - w) / 2, y = box.Y + (box.Height - h) / 2;
                var properties = new ThumbnailProperties
                {
                    Flags = 1 | 4 | 8, // destination, opacity, visibility
                    Destination = new Rect { Left = x, Top = y, Right = x + w, Bottom = y + h },
                    Opacity = (byte)(index == current ? 255 : 190), Visible = 1
                };
                if (DwmUpdateThumbnailProperties(thumb, ref properties) == 0) stale.Remove(index);
            }
            foreach (int index in stale)
            {
                DwmUnregisterThumbnail(thumbnails[index]);
                thumbnails.Remove(index);
            }
        }

        static GraphicsPath Rounded(Rectangle box, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(box.Left, box.Top, d, d, 180, 90);
            path.AddArc(box.Right - d, box.Top, d, d, 270, 90);
            path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
            path.AddArc(box.Left, box.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            Color text = Color.FromArgb(246, 248, 253), muted = Color.FromArgb(188, 195, 207);
            using (var heading = new Font("Segoe UI Semibold", Px(14), GraphicsUnit.Pixel))
            using (var caption = new Font("Segoe UI", Px(13), GraphicsUnit.Pixel))
            using (var line = new Pen(accent, Px(2)))
            using (var card = new SolidBrush(Color.FromArgb(40, 43, 51)))
            using (var tint = new SolidBrush(Color.FromArgb(34, accent)))
            using (var shadow = new SolidBrush(Color.FromArgb(19, 21, 26)))
            {
                var band = new Rectangle(margin + Px(4), 0, Width - 2 * (margin + Px(4)), header);
                string counter = (current + 1) + " / " + windows.Count;
                TextRenderer.DrawText(g, counter, heading, band, accent, flags | TextFormatFlags.Right);
                band.Width = Math.Max(1, band.Width - TextRenderer.MeasureText(counter, heading).Width - gap);
                TextRenderer.DrawText(g, L.T("Переключение окон", "Switch windows"), heading, band, text, flags);
                for (int slot = 0; slot < slots; ++slot)
                {
                    int index = IndexAt(slot);
                    bool chosen = index == current;
                    var box = Card(slot);
                    var preview = Preview(slot);
                    using (var outline = Rounded(box, Px(10)))
                    {
                        g.FillPath(card, outline);
                        if (chosen)
                        {
                            g.FillPath(tint, outline);
                            g.DrawPath(line, outline);
                        }
                    }
                    g.FillRectangle(shadow, preview);
                    string title = windows[index].Title;
                    if (String.IsNullOrWhiteSpace(title)) title = L.T("Окно ", "Window ") + (index + 1);
                    if (!thumbnails.ContainsKey(index))
                    {
                        // The source may already have closed or may block capture.
                        int side = Math.Min(Px(32), preview.Height);
                        g.DrawIcon(SystemIcons.Application, new Rectangle(preview.X + (preview.Width - side) / 2,
                            preview.Y + (preview.Height - side) / 2, side, side));
                    }
                    var label = new Rectangle(preview.Left, preview.Bottom, preview.Width, box.Bottom - preview.Bottom);
                    TextRenderer.DrawText(g, title, caption, label, chosen ? text : muted, flags | TextFormatFlags.HorizontalCenter);
                }
            }
            base.OnPaint(e);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct ThumbnailProperties
        {
            public uint Flags;
            public Rect Destination, Source;
            public byte Opacity;
            public int Visible, ClientOnly;
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int bytes);
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr source, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out Size size);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref ThumbnailProperties properties);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
    }
}
