// KeyFlip — настраиваемые горячие клавиши и поле для их записи.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KeyFlip
{
    /// <summary>Сочетание клавиш: модификаторы + одна обычная клавиша. Vk == 0 — не задано.</summary>
    class Hotkey
    {
        public int Vk;
        public bool Ctrl, Alt, Shift, Win;

        public bool IsEmpty { get { return Vk == 0; } }

        public static Hotkey Parse(string s)
        {
            var h = new Hotkey();
            if (string.IsNullOrEmpty(s)) return h;
            foreach (var raw in s.Split('+'))
            {
                string p = raw.Trim();
                if (p.Length == 0) continue;
                switch (p.ToLowerInvariant())
                {
                    case "ctrl": h.Ctrl = true; break;
                    case "alt": h.Alt = true; break;
                    case "shift": h.Shift = true; break;
                    case "win": h.Win = true; break;
                    default:
                        Keys k;
                        int vk;
                        if (Enum.TryParse(p, true, out k)) h.Vk = (int)k & 0xFF;
                        else if (p.StartsWith("0x") && int.TryParse(p.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out vk)) h.Vk = vk & 0xFF;
                        break;
                }
            }
            if (h.Vk == 0) { h.Ctrl = h.Alt = h.Shift = h.Win = false; }
            return h;
        }

        /// <summary>Строка для settings.ini, например «Ctrl+Shift+Pause».</summary>
        public override string ToString()
        {
            if (IsEmpty) return "";
            var parts = new List<string>();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win) parts.Add("Win");
            parts.Add(((Keys)Vk).ToString());
            return string.Join("+", parts);
        }

        public bool Same(Hotkey o)
        {
            return o != null && !IsEmpty && Vk == o.Vk && Ctrl == o.Ctrl && Alt == o.Alt && Shift == o.Shift && Win == o.Win;
        }

        /// <summary>Подписи клавиш для отображения.</summary>
        public string[] Caps()
        {
            var parts = new List<string>();
            if (IsEmpty) return parts.ToArray();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win) parts.Add("Win");
            parts.Add(KeyName(Vk));
            return parts.ToArray();
        }

        public string Display { get { return IsEmpty ? "не задано" : string.Join(" + ", Caps()); } }

        public static string KeyName(int vk)
        {
            var k = (Keys)vk;
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (vk - (int)Keys.D0))).ToString();
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "Num " + (vk - (int)Keys.NumPad0);
            switch (k)
            {
                case Keys.Pause: return "Pause";
                case Keys.Cancel: return "Break";
                case Keys.Space: return "Пробел";
                case Keys.Return: return "Enter";
                case Keys.Back: return "Backspace";
                case Keys.Capital: return "Caps Lock";
                case Keys.Scroll: return "Scroll Lock";
                case Keys.NumLock: return "Num Lock";
                case Keys.PageUp: return "PgUp";
                case Keys.PageDown: return "PgDn";
                case Keys.Insert: return "Ins";
                case Keys.Delete: return "Del";
                case Keys.PrintScreen: return "PrtSc";
                case Keys.Apps: return "Menu";
                case Keys.Oemtilde: return "`";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.OemOpenBrackets: return "[";
                case Keys.Oem6: return "]";
                case Keys.Oem5: return "\\";
                case Keys.Oem1: return ";";
                case Keys.Oem7: return "'";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.Multiply: return "Num *";
                case Keys.Add: return "Num +";
                case Keys.Subtract: return "Num -";
                case Keys.Divide: return "Num /";
                case Keys.Decimal: return "Num .";
            }
            return k.ToString();
        }

        public static bool IsModifierVk(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0x5B || vk == 0x5C || (vk >= 0xA0 && vk <= 0xA5);
        }

        /// <summary>Клавиша, которая печатает символ (буква, цифра, пробел, знак).</summary>
        public static bool IsTypingVk(int vk)
        {
            return vk == 0x20 || (vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)
                || (vk >= 0xBA && vk <= 0xC0) || (vk >= 0xDB && vk <= 0xDF) || vk == 0xE2
                || vk == 0x0D || vk == 0x09 || vk == 0x08 || vk == 0x1B;
        }

        /// <summary>Пустая строка — можно назначить; иначе — почему нельзя.</summary>
        public string Problem()
        {
            if (IsEmpty) return "";
            if (Vk == 0x1B) return "Esc нельзя назначить";
            if (IsTypingVk(Vk) && !Ctrl && !Alt && !Win) return "С этой клавишей нужен Ctrl, Alt или Win";
            if (Ctrl && Alt && !Shift && !Win && Vk == 0x2E) return "Ctrl + Alt + Del занято Windows";
            return "";
        }
    }

    /// <summary>Поле «нажмите сочетание»: щелчок — запись, Backspace/Del — очистить, Esc — отмена.</summary>
    class HotkeyBox : Control
    {
        Hotkey value = new Hotkey();
        bool recording, hover, hoverClear;
        string warn;
        readonly Timer warnTimer = new Timer { Interval = 2200 };
        public event EventHandler ValueChanged;

        public HotkeyBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Size = new Size(Th.S(230), Th.S(36));
            Cursor = Cursors.Hand;
            TabStop = true;
            warnTimer.Tick += (s, e) => { warnTimer.Stop(); warn = null; Invalidate(); };
        }

        public Hotkey Value
        {
            get { return value; }
            set { this.value = value ?? new Hotkey(); Invalidate(); }
        }

        public void Warn(string text) { warn = text; warnTimer.Stop(); warnTimer.Start(); Invalidate(); }

        Rectangle ClearRect { get { return new Rectangle(Width - Th.S(30), (Height - Th.S(22)) / 2, Th.S(22), Th.S(22)); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = !value.IsEmpty && !recording && ClearRect.Contains(e.Location);
            if (h != hoverClear) { hoverClear = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = hoverClear = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!value.IsEmpty && !recording && ClearRect.Contains(e.Location)) { Set(new Hotkey()); return; }
            Focus();
            recording = !recording;
            warn = null;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnLostFocus(EventArgs e) { recording = false; Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData) { return true; }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
            if (!recording || (msg.Msg != WM_KEYDOWN && msg.Msg != WM_SYSKEYDOWN)) return base.ProcessCmdKey(ref msg, keyData);
            int vk = (int)(keyData & Keys.KeyCode);
            bool ctrl = (keyData & Keys.Control) != 0, alt = (keyData & Keys.Alt) != 0, shift = (keyData & Keys.Shift) != 0;
            bool win = Native.IsDown(0x5B) || Native.IsDown(0x5C);
            if (Hotkey.IsModifierVk(vk)) { Invalidate(); return true; }   // ждём основную клавишу
            if (!ctrl && !alt && !shift && !win)
            {
                if (vk == 0x1B) { recording = false; Invalidate(); return true; }               // Esc — отмена
                if (vk == 0x08 || vk == 0x2E) { recording = false; Set(new Hotkey()); return true; } // очистить
            }
            var h = new Hotkey { Vk = vk, Ctrl = ctrl, Alt = alt, Shift = shift, Win = win };
            string p = h.Problem();
            if (p.Length > 0) { Warn(p); return true; }
            recording = false;
            Set(h);
            return true;
        }

        void Set(Hotkey h)
        {
            value = h; warn = null; Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Th.Card);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color border = recording ? Th.Accent : (hover ? Th.Sub : Th.Border);
            using (var p = Th.Round(r, Th.S(7)))
            {
                using (var b = new SolidBrush(Th.Input)) g.FillPath(b, p);
                using (var pen = new Pen(border, recording ? Th.S(1.6f) : 1f)) g.DrawPath(pen, p);
            }
            using (var fs = new Font(Th.Ui, 9f))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var tr = new RectangleF(Th.S(10), 0, Width - Th.S(20), Height);
                if (warn != null)
                {
                    using (var b = new SolidBrush(Color.FromArgb(0xE5, 0x48, 0x4D))) g.DrawString(warn, fs, b, tr, sf);
                    return;
                }
                if (recording)
                {
                    using (var b = new SolidBrush(Th.Accent)) g.DrawString("Нажмите сочетание…", fs, b, tr, sf);
                    return;
                }
                if (value.IsEmpty)
                {
                    using (var b = new SolidBrush(Th.Sub)) g.DrawString("Не задано — нажмите здесь", fs, b, tr, sf);
                    return;
                }
            }
            // клавиши-«кнопки»
            float x = Th.S(8), kh = Th.S(24), y = (Height - kh) / 2f;
            using (var fk = new Font(Th.Ui, 8.5f, FontStyle.Bold))
            using (var bt = new SolidBrush(Th.Text)) using (var bs = new SolidBrush(Th.Sub))
            using (var sfc = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                var caps = value.Caps();
                for (int i = 0; i < caps.Length; i++)
                {
                    if (i > 0) { g.DrawString("+", fk, bs, x - Th.S(1), y + Th.S(4)); x += Th.S(12); }
                    float kw = g.MeasureString(caps[i], fk).Width + Th.S(12);
                    var kr = new RectangleF(x, y, kw, kh - Th.S(2));
                    using (var p = Th.Round(kr, Th.S(5)))
                    {
                        using (var b = new SolidBrush(Th.Card)) g.FillPath(b, p);
                        using (var pen = new Pen(Th.Border)) g.DrawPath(pen, p);
                    }
                    using (var pen = new Pen(Th.Border, Th.S(2))) g.DrawLine(pen, kr.X + Th.S(4), kr.Bottom, kr.Right - Th.S(4), kr.Bottom);
                    g.DrawString(caps[i], fk, bt, kr, sfc);
                    x += kw + Th.S(4);
                }
            }
            // кнопка очистки
            var cr = ClearRect;
            if (hoverClear)
                using (var b = new SolidBrush(Th.Hover)) g.FillEllipse(b, cr);
            using (var pen = new Pen(hoverClear ? Th.Text : Th.Sub, Th.S(1.4f)))
            {
                float c = Th.S(5);
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(pen, cx - c, cy - c, cx + c, cy + c);
                g.DrawLine(pen, cx - c, cy + c, cx + c, cy - c);
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) warnTimer.Dispose(); base.Dispose(disposing); }
    }
}
