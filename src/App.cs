// KeyFlip — автоматический переключатель раскладки (en / ru / uk) для Windows.
// Сборка: build.cmd (нужен только встроенный в Windows csc.exe из .NET Framework 4.x)
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("KeyFlip")]
[assembly: System.Reflection.AssemblyProduct("KeyFlip")]
[assembly: System.Reflection.AssemblyDescription("Автоматический переключатель раскладки")]
[assembly: System.Reflection.AssemblyVersion("1.7.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.7.0.0")]

namespace KeyFlip
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (TrayHome.RelaunchFromHome(args)) return;
            bool updated = args.Contains("--updated");
            bool created;
            using (var mutex = new Mutex(true, "KeyFlip_SingleInstance_v1", out created))
            {
                if (!created)
                {
                    bool got = false;
                    if (updated) { try { got = mutex.WaitOne(15000); } catch (AbandonedMutexException) { got = true; } }
                    if (!got) return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Th.Init();
                var loader = new Thread(() => { try { Lexicon.Load(); } catch { } }) { IsBackground = true };
                loader.Start();
                if (updated) new Thread(Updater.Cleanup) { IsBackground = true }.Start();
                using (var app = new App(updated)) Application.Run(app);
            }
        }
    }

    class App : ApplicationContext
    {
        public readonly Settings S;
        public readonly Switcher Switcher;
        public readonly Icon AppIcon;
        readonly Control invoker;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem miAuto;
        readonly System.Windows.Forms.Timer poll, updTimer;
        readonly Osd osd;
        SettingsForm settings;
        string shownCode; bool shownAuto; IntPtr shownIcon;
        int layoutCount;
        SoundPlayer click;

        public string UpdateStatus = "";
        public bool UpdateBusy;

        public App(bool updated)
        {
            S = Settings.Load();
            invoker = new Control(); invoker.CreateControl();
            Switcher = new Switcher(S, invoker);
            Switcher.Converted += OnConverted;
            Switcher.Notice += (title, on) => RefreshTray();
            AppIcon = MakeAppIcon();
            osd = new Osd();

            menu = new ContextMenuStrip { Renderer = new MenuRenderer(), Font = new Font(Th.Ui, 9.5f) };
            var head = new ToolStripMenuItem("KeyFlip " + Updater.CurrentText) { Enabled = false };
            miAuto = new ToolStripMenuItem("Автоисправление", null, (s, e) => { S.AutoSwitch = !S.AutoSwitch; S.Save(); RefreshTray(); });
            menu.Items.Add(head);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miAuto);
            menu.Items.Add("Настройки…", null, (s, e) => OpenSettings(null));
            menu.Items.Add("Журнал исправлений", null, (s, e) => OpenSettings("Журнал"));
            menu.Items.Add("Проверить обновления", null, (s, e) => { OpenSettings("О программе"); CheckUpdates(true); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выход", null, (s, e) => ExitThread());
            menu.Opening += (s, e) =>
            {
                miAuto.Checked = S.AutoSwitch;
                var hk = Hotkey.Parse(S.HkAuto);
                miAuto.ShortcutKeyDisplayString = hk.IsEmpty ? "" : hk.Display;
            };

            tray = new NotifyIcon { ContextMenuStrip = menu, Text = "KeyFlip", Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) OpenSettings(null); };
            tray.BalloonTipClicked += (s, e) => { OpenSettings("О программе"); };

            // автозапуск всегда указывает на текущее место программы
            if (AutostartEnabled) SetAutostart(true);
            // закрепить значок на панели задач (запись в реестре появляется не сразу)
            int pinTicks = 0;
            var pin = new System.Windows.Forms.Timer { Interval = 3000 };
            pin.Tick += (s, e) => { if (S.PinTray) TrayHome.Pin(); if (++pinTicks >= 10) { pin.Stop(); pin.Dispose(); } };
            pin.Start();

            poll = new System.Windows.Forms.Timer { Interval = 250 };
            poll.Tick += (s, e) => Poll();
            poll.Start();
            RefreshTray();

            updTimer = new System.Windows.Forms.Timer { Interval = 15000 };
            updTimer.Tick += (s, e) => { updTimer.Interval = 24 * 3600 * 1000; if (S.AutoUpdate) CheckUpdates(false); };
            updTimer.Start();

            if (updated)
                tray.ShowBalloonTip(4000, "KeyFlip обновлён", "Установлена версия " + Updater.CurrentText + ".", ToolTipIcon.Info);
            else if (!File.Exists(Path.Combine(Settings.Dir, "settings.ini")))
            {
                S.Save();
                tray.ShowBalloonTip(5000, "KeyFlip работает", "Пишите как обычно — слова не в той раскладке исправятся сами. Нажмите на значок, чтобы открыть настройки.", ToolTipIcon.Info);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Switcher.Dispose();
                poll.Dispose(); updTimer.Dispose();
                tray.Visible = false; tray.Dispose();
                if (shownIcon != IntPtr.Zero) Native.DestroyIcon(shownIcon);
                S.Save();
            }
            base.Dispose(disposing);
        }

        protected override void ExitThreadCore()
        {
            if (settings != null && !settings.IsDisposed) settings.Close();
            tray.Visible = false;
            base.ExitThreadCore();
        }

        // ---------------------------------------------------------------- трей
        public string CurrentCode()
        {
            try
            {
                var l = Switcher.Find(Native.CurrentLayout());
                return l != null ? l.Code : null;
            }
            catch { return null; }
        }

        void Poll()
        {
            if (++layoutCount % 20 == 0)
            {
                var arr = new IntPtr[64];
                int n = Native.GetKeyboardLayoutList(64, arr);
                var all = Switcher.All;
                if (n != all.Count || !all.All(l => arr.Take(n).Contains(l.Hkl))) Switcher.RefreshLayouts();
            }
            RefreshTray();
        }

        public void RefreshTray()
        {
            // окна консоли и сам KeyFlip не сообщают раскладку — показываем последнюю известную
            string code = CurrentCode() ?? shownCode ?? "··";
            if (code == shownCode && S.AutoSwitch == shownAuto && shownIcon != IntPtr.Zero) return;
            shownCode = code; shownAuto = S.AutoSwitch;
            int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
            using (var bmp = new Bitmap(size, size))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    Th.Smooth(g);
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    var r = new RectangleF(0, size * 0.12f, size - 0.5f, size * 0.76f);
                    Th.DrawBadge(g, r, code, size * 0.48f, !S.AutoSwitch && false);
                    if (!S.AutoSwitch)
                    {   // точка-индикатор «на паузе»
                        float d = size * 0.36f;
                        using (var b = new SolidBrush(Color.FromArgb(0x8A, 0x8A, 0x92))) g.FillEllipse(b, size - d, size - d, d, d);
                        using (var p = new Pen(Color.White, Math.Max(1, size / 16f))) g.DrawEllipse(p, size - d, size - d, d - 0.5f, d - 0.5f);
                    }
                }
                IntPtr h = bmp.GetHicon();
                tray.Icon = Icon.FromHandle(h);
                if (shownIcon != IntPtr.Zero) Native.DestroyIcon(shownIcon);
                shownIcon = h;
            }
            tray.Text = "KeyFlip — " + (S.AutoSwitch ? "автоисправление включено" : "автоисправление выключено");
        }

        void OpenSettings(string page)
        {
            if (settings == null || settings.IsDisposed)
            {
                Switcher.RefreshLayouts();
                settings = new SettingsForm(this);
                settings.FormClosed += (s, e) => { settings = null; RefreshTray(); };
                settings.Show();
            }
            if (page != null) settings.ShowPage(page);
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            settings.Activate();
        }

        // ---------------------------------------------------------------- обратная связь
        void OnConverted(JournalEntry e)
        {
            RefreshTray();
            if (S.Sound) PlayClick();
            if (S.Popup) osd.ShowNear(e.From, e.To, e.Lang);
        }

        void PlayClick()
        {
            try
            {
                if (click == null) click = new SoundPlayer(MakeClick());
                click.Play();
            }
            catch { }
        }

        /// <summary>Короткий мягкий щелчок (WAV в памяти).</summary>
        static MemoryStream MakeClick()
        {
            const int rate = 22050; int n = rate * 55 / 1000;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray());
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / rate;
                double env = Math.Exp(-t * 90) * Math.Min(1, i / 40.0);
                double v = (Math.Sin(2 * Math.PI * 1320 * t) * 0.6 + Math.Sin(2 * Math.PI * 1980 * t) * 0.25) * env;
                w.Write((short)(v * 9000));
            }
            ms.Position = 0;
            return ms;
        }

        // ---------------------------------------------------------------- значок программы
        public void DrawLogo(Graphics g, RectangleF r)
        {
            using (var p = Th.Round(r, r.Width * 0.26f))
            using (var b = new LinearGradientBrush(r, Color.FromArgb(0x5B, 0x6C, 0xFF), Color.FromArgb(0xA8, 0x5C, 0xF5), 45f))
                g.FillPath(b, p);
            using (var f = new Font(Th.Ui, r.Height * 0.36f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                var top = new RectangleF(r.X, r.Y + r.Height * 0.06f, r.Width * 0.62f, r.Height * 0.56f);
                var bot = new RectangleF(r.X + r.Width * 0.38f, r.Y + r.Height * 0.40f, r.Width * 0.62f, r.Height * 0.56f);
                g.DrawString("A", f, Brushes.White, top, sf);
                using (var b = new SolidBrush(Color.FromArgb(220, 255, 255, 255))) g.DrawString("Я", f, b, bot, sf);
            }
        }

        Icon MakeAppIcon()
        {
            try
            {
                var ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (ico != null) return ico;
            }
            catch { }
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp)) { Th.Smooth(g); DrawLogo(g, new RectangleF(1, 1, 30, 30)); }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        // ---------------------------------------------------------------- автозапуск
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool AutostartEnabled
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("KeyFlip") != null; }
                catch { return false; }
            }
        }

        public static void SetAutostart(bool on) { SetAutostart(on, Application.ExecutablePath); }

        public static void SetAutostart(bool on, string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("KeyFlip", "\"" + exe + "\"");
                    else k.DeleteValue("KeyFlip", false);
                }
            }
            catch (Exception ex) { MessageBox.Show("Не удалось изменить автозапуск: " + ex.Message, "KeyFlip"); }
        }

        // ---------------------------------------------------------------- обновления
        void SetStatus(string text, int progress)
        {
            UpdateStatus = text;
            if (settings != null && !settings.IsDisposed) settings.SetUpdateStatus(text, progress);
        }

        public void CheckUpdates(bool manual)
        {
            if (UpdateBusy) return;
            UpdateBusy = true;
            SetStatus("Проверяю обновления…", -1);
            new Thread(() =>
            {
                ReleaseInfo r = null; string err = null;
                try { r = Updater.Latest(); }
                catch (Exception ex) { err = ex.Message; }
                invoker.BeginInvoke(new Action(() => UpdateChecked(r, err, manual)));
            }) { IsBackground = true }.Start();
        }

        void UpdateChecked(ReleaseInfo r, string err, bool manual)
        {
            UpdateBusy = false;
            if (err != null)
            {
                SetStatus("Не удалось проверить обновления: " + err, -1);
                return;
            }
            if (!Updater.IsNewer(r))
            {
                SetStatus("У вас последняя версия (" + Updater.CurrentText + "). Проверено в " + DateTime.Now.ToString("HH:mm") + ".", -1);
                return;
            }
            SetStatus("Доступна версия " + r.Tag.TrimStart('v') + ".", -1);
            if (!manual && S.SkipVersion == r.Tag) return;
            AskInstall(r);
        }

        void AskInstall(ReleaseInfo r)
        {
            using (var dlg = new UpdateDialog(r, AppIcon))
            {
                var res = dlg.ShowDialog(settings != null && !settings.IsDisposed ? (IWin32Window)settings : null);
                if (res == DialogResult.Ignore) { S.SkipVersion = r.Tag; S.Save(); return; }
                if (res != DialogResult.OK) return;
            }
            UpdateBusy = true;
            SetStatus("Скачиваю версию " + r.Tag.TrimStart('v') + "…", 0);
            new Thread(() =>
            {
                string err = null;
                try { Updater.Install(r, p => invoker.BeginInvoke(new Action(() => SetStatus("Скачиваю версию " + r.Tag.TrimStart('v') + "… " + p + "%", p)))); }
                catch (Exception ex) { err = ex.Message; }
                invoker.BeginInvoke(new Action(() =>
                {
                    UpdateBusy = false;
                    if (err == null) { S.Save(); ExitThread(); return; }
                    SetStatus("Ошибка обновления: " + err, -1);
                    if (MessageBox.Show("Не удалось установить обновление:\n" + err + "\n\nОткрыть страницу загрузки?", "KeyFlip",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        try { Process.Start(r.PageUrl); } catch { }
                }));
            }) { IsBackground = true }.Start();
        }
    }

    /// <summary>Окно «Доступно обновление».</summary>
    class UpdateDialog : Form
    {
        public UpdateDialog(ReleaseInfo r, Icon icon)
        {
            Text = "Обновление KeyFlip"; Icon = icon;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true; TopMost = true;
            BackColor = Th.Bg; ClientSize = new Size(Th.S(460), Th.S(340));
            Font = new Font(Th.Ui, 9.5f);

            var t = new Label { Text = "Доступна новая версия", Font = new Font(Th.Ui, 15f, FontStyle.Bold), ForeColor = Th.Text, AutoSize = true, Location = new Point(Th.S(24), Th.S(20)) };
            var v = new Label { Text = Updater.CurrentText + "  →  " + r.Tag.TrimStart('v'), Font = new Font(Th.Ui, 10f), ForeColor = Th.Accent, AutoSize = true, Location = new Point(Th.S(26), Th.S(56)) };
            var notes = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                BackColor = Th.Card, ForeColor = Th.Text, Font = new Font(Th.Ui, 9.5f),
                Text = string.IsNullOrEmpty(r.Notes) ? "Описание изменений не указано." : r.Notes.Replace("\r\n", "\n").Replace("\n", Environment.NewLine),
                Bounds = new Rectangle(Th.S(36), Th.S(100), Th.S(388), Th.S(160))
            };
            var box = new Card { Bounds = new Rectangle(Th.S(24), Th.S(90), Th.S(412), Th.S(180)) };
            var ok = new FlatBtn("Обновить сейчас", true);
            var later = new FlatBtn("Позже", false);
            var skip = new FlatBtn("Пропустить версию", false);
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; };
            later.Click += (s, e) => { DialogResult = DialogResult.Cancel; };
            skip.Click += (s, e) => { DialogResult = DialogResult.Ignore; };
            int by = Th.S(288);
            ok.Location = new Point(ClientSize.Width - Th.S(24) - ok.Width, by);
            later.Location = new Point(ok.Left - Th.S(8) - later.Width, by);
            skip.Location = new Point(Th.S(24), by);
            Controls.AddRange(new Control[] { t, v, notes, box, ok, later, skip });
            notes.BringToFront();
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Th.DarkTitle(this); }
    }

    /// <summary>Всплывающая подсказка у курсора: «ghbdtn → привет».</summary>
    class Osd : Form
    {
        string from = "", to = "", code = "";
        readonly System.Windows.Forms.Timer fade = new System.Windows.Forms.Timer { Interval = 30 };
        int life;

        public Osd()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; BackColor = Th.Card;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            fade.Tick += (s, e) =>
            {
                life--;
                if (life < 12) Opacity = Math.Max(0, life / 12.0) * 0.97;
                if (life <= 0) { fade.Stop(); Hide(); }
            };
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

        public void ShowNear(string f, string t, string c)
        {
            from = f; to = t; code = c;
            using (var g = CreateGraphics())
            using (var ft = new Font(Th.Ui, 10f)) using (var fb = new Font(Th.Ui, 10f, FontStyle.Bold))
            {
                int w = (int)(g.MeasureString(from, ft).Width + g.MeasureString(to, fb).Width) + Th.S(100);
                Size = new Size(Math.Min(w, Th.S(520)), Th.S(36));
            }
            var caret = Native.CaretRect();
            Point p = caret.HasValue ? new Point(caret.Value.Left, caret.Value.Bottom + Th.S(8)) : new Point(Cursor.Position.X + Th.S(16), Cursor.Position.Y + Th.S(20));
            var scr = Screen.FromPoint(p).WorkingArea;
            if (p.X + Width > scr.Right) p.X = scr.Right - Width - 4;
            if (p.Y + Height > scr.Bottom) p.Y = (caret.HasValue ? caret.Value.Top : p.Y) - Height - Th.S(8);
            Location = p;
            var oldRegion = Region;
            Region = Region.FromHrgn(Native.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, Th.S(14), Th.S(14)));
            if (oldRegion != null) oldRegion.Dispose();
            Opacity = 0.97; life = 50;
            if (!Visible) Show();
            Invalidate();
            fade.Stop(); fade.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            g.Clear(Th.Card);
            using (var p = Th.Round(new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f), Th.S(7)))
            using (var pen = new Pen(Th.Border)) g.DrawPath(pen, p);
            Th.DrawBadge(g, new RectangleF(Th.S(9), Th.S(8), Th.S(28), Th.S(20)), code, Th.S(10), false);
            float x = Th.S(46);
            using (var ft = new Font(Th.Ui, 10f)) using (var fb = new Font(Th.Ui, 10f, FontStyle.Bold))
            using (var bs = new SolidBrush(Th.Sub)) using (var bt = new SolidBrush(Th.Text))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                var h = new RectangleF(x, 0, Width, Height);
                if (to.Length == 0) { g.DrawString(from, fb, bt, h, sf); return; }
                g.DrawString(from, ft, bs, h, sf);
                x += g.MeasureString(from, ft).Width + Th.S(2);
                g.DrawString("→", ft, bs, new RectangleF(x, 0, Width, Height), sf);
                x += Th.S(22);
                g.DrawString(to, fb, bt, new RectangleF(x, 0, Width - x - Th.S(8), Height), sf);
            }
        }
    }
}
