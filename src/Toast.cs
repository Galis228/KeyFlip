// KeyFlip — небольшое всплывающее уведомление «функция включена / выключена».
using System;
using System.Drawing;
using System.Windows.Forms;

namespace KeyFlip
{
    class Toast : Form
    {
        string title = "", state = "";
        bool on;
        readonly Timer timer = new Timer { Interval = 25 };
        int life;          // тики до исчезновения
        const int FadeIn = 6, Hold = 70, FadeOut = 12;

        public Toast()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; BackColor = Th.Card;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            timer.Tick += (s, e) => Step();
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x8 | 0x20; // NOACTIVATE | TOOLWINDOW | TOPMOST | TRANSPARENT
                return cp;
            }
        }

        /// <summary>Показывает «title — включено/выключено». anchor — окно, внизу которого показать (или null — у трея).</summary>
        public void ShowState(string title, bool on, Form anchor)
        {
            this.title = title; this.on = on;
            state = on ? "Включено" : "Выключено";
            using (var g = CreateGraphics())
            using (var ft = new Font(Th.Ui, 10f, FontStyle.Bold)) using (var fs = new Font(Th.Ui, 9f))
            {
                int w = (int)Math.Max(g.MeasureString(title, ft).Width, g.MeasureString(state, fs).Width) + Th.S(88);
                Size = new Size(Math.Min(Math.Max(w, Th.S(220)), Th.S(460)), Th.S(58));
            }
            Point p;
            if (anchor != null && anchor.Visible && anchor.WindowState != FormWindowState.Minimized)
            {
                var r = anchor.Bounds;
                p = new Point(r.Left + (r.Width - Width) / 2, r.Bottom - Height - Th.S(28));
            }
            else
            {
                var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                p = new Point(wa.Right - Width - Th.S(16), wa.Bottom - Height - Th.S(16));
            }
            Location = p;
            var old = Region;
            using (var path = Th.Round(new RectangleF(0, 0, Width, Height), Th.S(9))) Region = new Region(path);
            if (old != null) old.Dispose();
            if (!Visible) { Opacity = 0; life = FadeIn + Hold + FadeOut; Show(); }
            else life = Hold + FadeOut;              // уже на экране — просто обновляем и продлеваем
            Invalidate();
            timer.Start();
        }

        void Step()
        {
            life--;
            int total = FadeIn + Hold + FadeOut;
            if (life > Hold + FadeOut) Opacity = Math.Min(0.97, (total - life) / (double)FadeIn * 0.97);
            else if (life > FadeOut) Opacity = 0.97;
            else Opacity = Math.Max(0, life / (double)FadeOut) * 0.97;
            if (life <= 0) { timer.Stop(); Hide(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            g.Clear(Th.Card);
            using (var p = Th.Round(new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f), Th.S(9)))
            using (var pen = new Pen(Th.Border)) g.DrawPath(pen, p);

            // мини-переключатель слева
            var tr = new RectangleF(Th.S(16), (Height - Th.S(22)) / 2f, Th.S(40), Th.S(22));
            Color off = Th.Dark ? Color.FromArgb(0x3A, 0x3A, 0x42) : Color.FromArgb(0xD5, 0xD8, 0xE0);
            using (var p = Th.Round(tr, tr.Height / 2))
            using (var b = new SolidBrush(on ? Th.Accent : off)) g.FillPath(b, p);
            float d = tr.Height - Th.S(6);
            float x = on ? tr.Right - Th.S(3) - d : tr.X + Th.S(3);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x, tr.Y + Th.S(3), d, d);

            float tx = Th.S(70);
            using (var ft = new Font(Th.Ui, 10f, FontStyle.Bold)) using (var fs = new Font(Th.Ui, 9f))
            using (var bt = new SolidBrush(Th.Text)) using (var bs = new SolidBrush(on ? Th.Accent : Th.Sub))
            using (var sf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                g.DrawString(title, ft, bt, new RectangleF(tx, Th.S(9), Width - tx - Th.S(12), Th.S(22)), sf);
                g.DrawString(state, fs, bs, new RectangleF(tx, Th.S(30), Width - tx - Th.S(12), Th.S(20)), sf);
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }
}
