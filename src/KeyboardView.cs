// Controlli grafici: tastiera disegnata cliccabile e area di cattura dei tasti.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace F99ProManager
{
    public class RawKeyEventArgs : EventArgs
    {
        public int Vk;
        public int Scan;
        public bool Ext;
        public bool Down;

        public RawKeyEventArgs(int vk, int scan, bool ext, bool down)
        {
            Vk = vk;
            Scan = scan;
            Ext = ext;
            Down = down;
        }
    }

    /// <summary>Controllo che, quando ha il focus, riceve tutti i tasti (anche Tab, frecce, Alt, F10).</summary>
    public class CaptureControl : Control
    {
        private const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;

        public bool CaptureKeys;
        public event EventHandler<RawKeyEventArgs> RawKey;

        public CaptureControl()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = true;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return CaptureKeys || base.IsInputKey(keyData);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (CaptureKeys) return false;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (CaptureKeys) return false;
            return base.ProcessDialogKey(keyData);
        }

        protected override void WndProc(ref Message m)
        {
            int msg = m.Msg;
            if (CaptureKeys && (msg == WM_KEYDOWN || msg == WM_KEYUP || msg == WM_SYSKEYDOWN || msg == WM_SYSKEYUP))
            {
                long lp = m.LParam.ToInt64();
                int scan = (int)((lp >> 16) & 0xFF);
                bool ext = ((lp >> 24) & 1) != 0;
                bool repeat = ((lp >> 30) & 1) != 0;
                bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                int vk = (int)(m.WParam.ToInt64() & 0xFFFF);
                if (!(down && repeat))
                {
                    var h = RawKey;
                    if (h != null) h(this, new RawKeyEventArgs(vk, scan, ext, down));
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            base.OnMouseDown(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }
    }

    /// <summary>Piccola area su cui cliccare per registrare le macro.</summary>
    public class CapturePad : CaptureControl
    {
        public string IdleText = "Clicca qui e premi i tasti";
        public string ActiveText = "In ascolto: premi i tasti…";

        public CapturePad()
        {
            CaptureKeys = true;
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Focused ? Color.FromArgb(232, 244, 255) : Color.FromArgb(248, 248, 250));
            using (var pen = new Pen(Focused ? Color.FromArgb(0, 120, 215) : Color.Silver, Focused ? 2f : 1f))
                g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            TextRenderer.DrawText(g, Focused ? ActiveText : IdleText, Font, ClientRectangle,
                Focused ? Color.FromArgb(0, 90, 170) : Color.Gray,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
    }

    /// <summary>Tastiera F99 Pro disegnata. Ogni tasto è identificato dal suo slot.</summary>
    public class KeyboardView : CaptureControl
    {
        public readonly Dictionary<int, Color> Fill = new Dictionary<int, Color>();
        public readonly Dictionary<int, string> SubLabels = new Dictionary<int, string>();
        public readonly HashSet<int> Pressed = new HashSet<int>();
        public readonly HashSet<int> Marked = new HashSet<int>();
        public int Selected = -1;
        public string Hint;

        public event Action<int, MouseButtons> SlotMouse;

        private const float BX = 10f, BY = 18f, BW = 642f, BH = 204f;
        private float scale = 1f, ox, oy;
        private int lastDrag = -1;

        public KeyboardView()
        {
            BackColor = Color.FromArgb(250, 250, 252);
        }

        private void Transform()
        {
            scale = Math.Min((Width - 16) / BW, (Height - 16) / BH);
            if (scale <= 0.05f) scale = 0.05f;
            ox = (Width - BW * scale) / 2f - BX * scale;
            oy = (Height - BH * scale) / 2f - BY * scale;
        }

        private RectangleF KeyRect(KeyDef k)
        {
            return new RectangleF(ox + k.X * scale, oy + k.Y * scale, k.W * scale, k.H * scale);
        }

        public int HitTest(Point p)
        {
            Transform();
            foreach (var k in KeyDb.Keys)
                if (KeyRect(k).Contains(p)) return k.Slot;
            return -1;
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d < 1) d = 1;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static bool IsDark(Color c)
        {
            return (c.R * 299 + c.G * 587 + c.B * 114) / 1000 < 128;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Transform();
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            var body = new RectangleF(ox + BX * scale, oy + BY * scale, BW * scale, BH * scale);
            using (var path = RoundRect(body, 10 * scale))
            using (var b = new SolidBrush(Color.FromArgb(52, 56, 66)))
                g.FillPath(b, path);

            float fontSize = Math.Max(6f, 6.6f * scale);
            using (var font = new Font("Segoe UI", fontSize, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", Math.Max(5.5f, 5.4f * scale), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                foreach (var k in KeyDb.Keys)
                {
                    RectangleF r = KeyRect(k);
                    Color fill;
                    if (!Fill.TryGetValue(k.Slot, out fill)) fill = Color.FromArgb(232, 233, 238);
                    if (Pressed.Contains(k.Slot)) fill = Color.FromArgb(40, 200, 90);

                    if (k.Round)
                    {
                        var c = new RectangleF(r.X - 2 * scale, r.Y - 1 * scale, r.Height + 2 * scale, r.Height + 2 * scale);
                        using (var b = new SolidBrush(fill)) g.FillEllipse(b, c);
                        using (var pen = new Pen(Color.FromArgb(150, 150, 160), 1.5f)) g.DrawEllipse(pen, c);
                        if (k.Slot == Selected)
                            using (var pen = new Pen(Color.FromArgb(0, 120, 215), 3f)) g.DrawEllipse(pen, c);
                        r = c;
                    }
                    else
                    {
                        using (var path = RoundRect(r, 3 * scale))
                        {
                            using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                            if (Marked.Contains(k.Slot))
                                using (var pen = new Pen(Color.Orange, 2.5f)) g.DrawPath(pen, path);
                            if (k.Slot == Selected)
                                using (var pen = new Pen(Color.FromArgb(0, 150, 255), 3f)) g.DrawPath(pen, path);
                        }
                    }

                    Color textColor = IsDark(fill) ? Color.White : Color.FromArgb(30, 30, 35);
                    string sub;
                    bool hasSub = SubLabels.TryGetValue(k.Slot, out sub) && !string.IsNullOrEmpty(sub);
                    var sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = hasSub ? StringAlignment.Near : StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    var textRect = new RectangleF(r.X + 1, r.Y + (hasSub ? 2 * scale : 0), r.Width - 2, r.Height);
                    using (var tb = new SolidBrush(textColor)) g.DrawString(k.Label, font, tb, textRect, sf);
                    if (hasSub)
                    {
                        var sf2 = new StringFormat();
                        sf2.Alignment = StringAlignment.Center;
                        sf2.LineAlignment = StringAlignment.Far;
                        sf2.Trimming = StringTrimming.EllipsisCharacter;
                        var subRect = new RectangleF(r.X + 1, r.Y, r.Width - 2, r.Height - 2 * scale);
                        using (var tb = new SolidBrush(IsDark(fill) ? Color.FromArgb(255, 210, 120) : Color.FromArgb(200, 80, 0)))
                            g.DrawString(sub, small, tb, subRect, sf2);
                    }
                }
            }

            if (!string.IsNullOrEmpty(Hint))
            {
                bool show = !CaptureKeys || !Focused;
                if (show)
                {
                    var hr = new Rectangle(0, 0, Width, (int)(oy + BY * scale));
                    TextRenderer.DrawText(g, Hint, Font, hr, Color.DimGray,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
            if (CaptureKeys && Focused)
            {
                using (var pen = new Pen(Color.FromArgb(40, 200, 90), 2f))
                    g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int slot = HitTest(e.Location);
            lastDrag = slot;
            if (slot >= 0)
            {
                var h = SlotMouse;
                if (h != null) h(slot, e.Button);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button == MouseButtons.None) return;
            int slot = HitTest(e.Location);
            if (slot >= 0 && slot != lastDrag)
            {
                lastDrag = slot;
                var h = SlotMouse;
                if (h != null) h(slot, e.Button);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            lastDrag = -1;
        }
    }
}
