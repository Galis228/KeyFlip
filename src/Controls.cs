// KeyFlip — тема и нарисованные вручную элементы интерфейса.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KeyFlip
{
    static class Th
    {
        public static bool Dark;
        public static Color Bg, Side, Card, Border, Text, Sub, Accent, AccentHover, Hover, Input, Good;
        public static float Scale = 1f;
        public static string Ui = "Segoe UI", Icons = "Segoe MDL2 Assets";

        public static void Init()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    Dark = k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
            }
            catch { Dark = false; }
            using (var f = new InstalledFontCollection())
                foreach (var fam in f.Families)
                    if (fam.Name == "Segoe Fluent Icons") Icons = fam.Name;
            if (Dark)
            {
                Bg = C(0x1B1B1F); Side = C(0x151518); Card = C(0x25252A); Border = C(0x323238);
                Text = C(0xEEEEF0); Sub = C(0x9C9CA6); Accent = C(0x7C8CFF); AccentHover = C(0x95A2FF);
                Hover = C(0x2E2E35); Input = C(0x1E1E22); Good = C(0x4ADE80);
            }
            else
            {
                Bg = C(0xF4F5F8); Side = C(0xEBEDF2); Card = C(0xFFFFFF); Border = C(0xE1E3E9);
                Text = C(0x1C1C21); Sub = C(0x6B6D78); Accent = C(0x4F63F0); AccentHover = C(0x3E52E0);
                Hover = C(0xE2E5EE); Input = C(0xF7F8FA); Good = C(0x16A34A);
            }
        }

        static Color C(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        public static int S(float px) { return (int)Math.Round(px * Scale); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static void DarkTitle(Form f)
        {
            try { int v = Dark ? 1 : 0; Native.DwmSetWindowAttribute(f.Handle, 20, ref v, 4); } catch { }
            try { int v = 2; Native.DwmSetWindowAttribute(f.Handle, 33, ref v, 4); } catch { } // скруглённые углы Win11
        }

        /// <summary>Цвет значка раскладки.</summary>
        public static void LangColors(string code, out Color back, out Color fore)
        {
            switch (code)
            {
                case "EN": back = Color.FromArgb(0x4F, 0x63, 0xF0); fore = Color.White; break;
                case "RU": back = Color.FromArgb(0xE5, 0x48, 0x4D); fore = Color.White; break;
                case "UA": back = Color.FromArgb(0xFF, 0xCC, 0x00); fore = Color.FromArgb(0x00, 0x4B, 0xA8); break;
                default: back = Color.FromArgb(0x8A, 0x8A, 0x92); fore = Color.White; break;
            }
        }

        public static void DrawBadge(Graphics g, RectangleF r, string code, float fontPx, bool dim)
        {
            Color back, fore; LangColors(code, out back, out fore);
            if (dim) { back = Color.FromArgb(0x8A, 0x8A, 0x92); fore = Color.White; }
            using (var p = Round(r, r.Height * 0.28f))
            using (var b = new SolidBrush(back)) g.FillPath(b, p);
            using (var f = new Font(Ui, fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(fore))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(code, f, b, new RectangleF(r.X - 4, r.Y + 0.5f, r.Width + 8, r.Height), sf);
        }
    }

    /// <summary>Переключатель в стиле Windows 11.</summary>
    class Toggle : Control
    {
        bool on; float pos; bool hover;
        readonly Timer anim = new Timer { Interval = 15 };
        public event EventHandler CheckedChanged;

        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(Th.S(44), Th.S(24));
            Cursor = Cursors.Hand;
            anim.Tick += (s, e) =>
            {
                float target = on ? 1 : 0;
                pos += (target - pos) * 0.35f;
                if (Math.Abs(target - pos) < 0.02f) { pos = target; anim.Stop(); }
                Invalidate();
            };
        }

        public bool Checked
        {
            get { return on; }
            set { if (on == value) return; on = value; if (IsHandleCreated && Visible) anim.Start(); else pos = on ? 1 : 0; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            Checked = !Checked;
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Th.Card);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            Color off = Th.Dark ? Color.FromArgb(0x3A, 0x3A, 0x42) : Color.FromArgb(0xD5, 0xD8, 0xE0);
            Color fill = Th.Mix(off, hover ? Th.AccentHover : Th.Accent, pos);
            if (!Enabled) fill = Th.Mix(off, Th.Card, 0.4f);
            using (var p = Th.Round(r, r.Height / 2))
            using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            float d = r.Height - Th.S(6);
            float x = r.X + Th.S(3) + (r.Width - d - Th.S(6)) * pos;
            using (var b = new SolidBrush(Enabled ? Color.White : Th.Mix(Color.White, Th.Card, 0.5f)))
                g.FillEllipse(b, x, r.Y + Th.S(3), d, d);
        }
    }

    /// <summary>Плоская кнопка со скруглением.</summary>
    class FlatBtn : Control
    {
        bool hover, down;
        public bool Primary;

        public FlatBtn(string text, bool primary)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Text = text; Primary = primary; Cursor = Cursors.Hand;
            Font = new Font(Th.Ui, 9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
            using (var g = CreateGraphics())
                Size = new Size((int)g.MeasureString(text, Font).Width + Th.S(34), Th.S(34));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Th.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color back, fore, border;
            if (Primary) { back = hover ? Th.AccentHover : Th.Accent; fore = Color.White; border = back; }
            else { back = hover ? Th.Hover : Th.Card; fore = Th.Text; border = Th.Border; }
            if (down) back = Th.Mix(back, Color.Black, 0.08f);
            if (!Enabled) { back = Th.Mix(back, Th.Bg, 0.5f); fore = Th.Sub; }
            using (var p = Th.Round(r, Th.S(7)))
            {
                using (var b = new SolidBrush(back)) g.FillPath(b, p);
                using (var pen = new Pen(border)) g.DrawPath(pen, p);
            }
            using (var b = new SolidBrush(fore))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(Text, Font, b, new RectangleF(0, 0, Width, Height), sf);
        }
    }

    /// <summary>Карточка — светлый блок со скруглёнными углами, внутри строки настроек.</summary>
    class Card : Panel
    {
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Th.Card;
            Padding = new Padding(Th.S(18), Th.S(6), Th.S(18), Th.S(6));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Th.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Th.Round(r, Th.S(10)))
            {
                using (var b = new SolidBrush(Th.Card)) g.FillPath(b, p);
                using (var pen = new Pen(Th.Border)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>Строка настройки: заголовок, пояснение и элемент справа.</summary>
    class Row : Control
    {
        public string Title, Desc, Glyph, Badge;
        public string[] Keys;
        public Control RightCtl;

        public Row(string glyph, string title, string desc, Control right)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Glyph = glyph; Title = title; Desc = desc; RightCtl = right; Tag = "row";
            BackColor = Th.Card;
            if (right != null) Controls.Add(right);
        }

        int TextLeft { get { return Glyph != null || Badge != null ? Th.S(56) : Th.S(18); } }
        int TextWidth { get { return Width - TextLeft - Th.S(18) - (RightCtl != null ? RightCtl.Width + Th.S(16) : 0); } }

        public int Measure(int width)
        {
            Width = width;
            int h = Th.S(14);
            using (var g = CreateGraphics())
            using (var ft = new Font(Th.Ui, 10f))
            using (var fd = new Font(Th.Ui, 8.75f))
            {
                h += (int)g.MeasureString(Title, ft, TextWidth).Height;
                if (Keys != null) h += Th.S(30);
                if (!string.IsNullOrEmpty(Desc)) h += (int)g.MeasureString(Desc, fd, TextWidth).Height + Th.S(2);
            }
            h += Th.S(14);
            return Math.Max(h, Th.S(60));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            if (RightCtl != null) RightCtl.Location = new Point(Width - Th.S(18) - RightCtl.Width, (Height - RightCtl.Height) / 2);
            base.OnLayout(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            g.Clear(Th.Card);
            int x = TextLeft, y = Th.S(14), w = TextWidth;
            if (Parent != null && Parent.Controls.IndexOf(this) > 0)
                using (var pen = new Pen(Th.Border)) g.DrawLine(pen, Th.S(15), 0, Width - Th.S(15), 0);
            using (var ft = new Font(Th.Ui, 10f))
            using (var fd = new Font(Th.Ui, 8.75f))
            using (var bt = new SolidBrush(Enabled ? Th.Text : Th.Sub))
            using (var bs = new SolidBrush(Th.Sub))
            {
                int textH = (int)g.MeasureString(Title, ft, w).Height;
                int total = textH + (Keys != null ? Th.S(30) : 0) + (string.IsNullOrEmpty(Desc) ? 0 : (int)g.MeasureString(Desc, fd, w).Height + Th.S(2));
                y = Math.Max(Th.S(10), (Height - total) / 2);
                if (Badge != null)
                    Th.DrawBadge(g, new RectangleF(Th.S(16), (Height - Th.S(22)) / 2f, Th.S(30), Th.S(22)), Badge, Th.S(10.5f), !Enabled);
                if (Glyph != null)
                    using (var fi = new Font(Th.Icons, 13f))
                    using (var bi = new SolidBrush(Th.Accent))
                        g.DrawString(Glyph, fi, bi, Th.S(18), (Height - Th.S(22)) / 2);
                g.DrawString(Title, ft, bt, new RectangleF(x, y, w, Height));
                y += textH;
                if (Keys != null)
                {
                    float kx = x; y += Th.S(4);
                    using (var fk = new Font(Th.Ui, 8.5f, FontStyle.Bold))
                        foreach (var k in Keys)
                        {
                            if (k == "+") { g.DrawString("+", fk, bs, kx, y + Th.S(3)); kx += Th.S(14); continue; }
                            if (k == "/") { g.DrawString("или", fd, bs, kx + Th.S(2), y + Th.S(3)); kx += Th.S(32); continue; }
                            float kw = g.MeasureString(k, fk).Width + Th.S(12);
                            var kr = new RectangleF(kx, y, kw, Th.S(22));
                            using (var p = Th.Round(kr, Th.S(5)))
                            {
                                using (var b = new SolidBrush(Th.Input)) g.FillPath(b, p);
                                using (var pen = new Pen(Th.Border)) g.DrawPath(pen, p);
                            }
                            using (var pen = new Pen(Th.Border, Th.S(2)))
                                g.DrawLine(pen, kr.X + Th.S(4), kr.Bottom, kr.Right - Th.S(4), kr.Bottom);
                            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                g.DrawString(k, fk, bt, kr, sf);
                            kx += kw + Th.S(6);
                        }
                    y += Th.S(26);
                }
                if (!string.IsNullOrEmpty(Desc))
                    g.DrawString(Desc, fd, bs, new RectangleF(x, y + Th.S(2), w, Height));
            }
        }
    }

    /// <summary>Пункт бокового меню.</summary>
    class NavItem : Control
    {
        public string Glyph; public bool Selected; bool hover;

        public NavItem(string glyph, string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Glyph = glyph; Text = text; Cursor = Cursors.Hand;
            Height = Th.S(40);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            g.Clear(Th.Side);
            var r = new RectangleF(Th.S(8), Th.S(2), Width - Th.S(16), Height - Th.S(4));
            if (Selected || hover)
                using (var p = Th.Round(r, Th.S(7)))
                using (var b = new SolidBrush(Selected ? (Th.Dark ? Color.FromArgb(0x2A, 0x2B, 0x36) : Color.White) : Th.Hover))
                    g.FillPath(b, p);
            if (Selected)
                using (var p = Th.Round(new RectangleF(r.X, r.Y + r.Height * 0.28f, Th.S(3), r.Height * 0.44f), Th.S(1.5f)))
                using (var b = new SolidBrush(Th.Accent)) g.FillPath(b, p);
            using (var fi = new Font(Th.Icons, 11.5f))
            using (var b = new SolidBrush(Selected ? Th.Accent : Th.Sub))
                g.DrawString(Glyph, fi, b, Th.S(22), (Height - Th.S(19)) / 2f);
            using (var f = new Font(Th.Ui, 10f, Selected ? FontStyle.Bold : FontStyle.Regular))
            using (var b = new SolidBrush(Th.Text))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
                g.DrawString(Text, f, b, new RectangleF(Th.S(52), 0, Width - Th.S(52), Height), sf);
        }
    }

    /// <summary>Тонкая полоса прогресса.</summary>
    class Progress : Control
    {
        int val;
        public int Value { get { return val; } set { val = Math.Max(0, Math.Min(100, value)); Invalidate(); } }
        public Progress()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Height = Th.S(6);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g); g.Clear(Parent != null ? Parent.BackColor : Th.Card);
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var p = Th.Round(r, r.Height / 2)) using (var b = new SolidBrush(Th.Border)) g.FillPath(b, p);
            if (val > 0)
                using (var p = Th.Round(new RectangleF(0, 0, Math.Max(r.Height, r.Width * val / 100f), r.Height), r.Height / 2))
                using (var b = new SolidBrush(Th.Accent)) g.FillPath(b, p);
        }
    }

    /// <summary>Меню трея в цветах темы.</summary>
    class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Th.Card; } }
        public override Color ImageMarginGradientBegin { get { return Th.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Th.Card; } }
        public override Color ImageMarginGradientEnd { get { return Th.Card; } }
        public override Color MenuBorder { get { return Th.Border; } }
        public override Color MenuItemBorder { get { return Th.Hover; } }
        public override Color MenuItemSelected { get { return Th.Hover; } }
        public override Color SeparatorDark { get { return Th.Border; } }
        public override Color SeparatorLight { get { return Th.Card; } }
        public override Color CheckBackground { get { return Th.Hover; } }
        public override Color CheckSelectedBackground { get { return Th.Hover; } }
        public override Color CheckPressedBackground { get { return Th.Hover; } }
    }

    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = true; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Th.Text : Th.Sub;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            var r = e.ImageRectangle;
            using (var pen = new Pen(Th.Accent, Th.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] {
                    new PointF(r.X + r.Width * 0.2f, r.Y + r.Height * 0.52f),
                    new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.74f),
                    new PointF(r.X + r.Width * 0.82f, r.Y + r.Height * 0.28f) });
        }
    }
}
