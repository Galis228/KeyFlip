// KeyFlip — окно настроек.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KeyFlip
{
    class SettingsForm : Form
    {
        readonly App app;
        readonly Settings S;
        readonly Panel side, content;
        readonly Label title;
        readonly List<NavItem> nav = new List<NavItem>();
        readonly Dictionary<NavItem, Func<List<Control>>> pages = new Dictionary<NavItem, Func<List<Control>>>();
        NavItem current;

        // элементы страницы «О программе», которые обновляются извне
        Label updStatus; FlatBtn updBtn; Progress updBar;
        Panel journalHost;

        public SettingsForm(App app)
        {
            this.app = app; S = app.S;
            Text = "KeyFlip";
            Icon = app.AppIcon;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Th.Bg;
            ClientSize = new Size(Th.S(840), Th.S(660));
            MinimumSize = new Size(Th.S(700), Th.S(480));
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font(Th.Ui, 9.5f);
            DoubleBuffered = true;

            side = new DoubleBufferedPanel { Dock = DockStyle.Left, Width = Th.S(220), BackColor = Th.Side };
            side.Paint += PaintSide;
            content = new DoubleBufferedPanel { Dock = DockStyle.Fill, BackColor = Th.Bg, AutoScroll = true, Padding = new Padding(Th.S(32), Th.S(4), Th.S(32), Th.S(24)) };
            title = new Label { AutoSize = false, Height = Th.S(56), Dock = DockStyle.Top, Font = new Font(Th.Ui, 19f, FontStyle.Bold), ForeColor = Th.Text, BackColor = Th.Bg, Padding = new Padding(Th.S(30), Th.S(14), 0, 0) };
            Controls.Add(content); Controls.Add(title); Controls.Add(side);

            AddNav("", "Главное", PageHome);
            AddNav("", "Языки", PageLangs);
            AddNav("", "Клавиши", PageKeys);
            AddNav("", "Исключения", PageExclusions);
            AddNav("", "Журнал", PageJournal);
            AddNav("", "О программе", PageAbout);
            int y = Th.S(96);
            foreach (var n in nav) { n.SetBounds(0, y, side.Width, Th.S(42)); side.Controls.Add(n); y += Th.S(44); }
            Open(nav[0]);
            content.Resize += (s, e) => LayoutPage();
            app.Switcher.Converted += OnConverted;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Th.DarkTitle(this); }
        protected override void OnFormClosed(FormClosedEventArgs e) { app.Switcher.Converted -= OnConverted; S.Save(); base.OnFormClosed(e); }

        void PaintSide(object sender, PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            var logo = new RectangleF(Th.S(22), Th.S(28), Th.S(38), Th.S(38));
            app.DrawLogo(g, logo);
            using (var f = new Font(Th.Ui, 13f, FontStyle.Bold)) using (var b = new SolidBrush(Th.Text))
                g.DrawString("KeyFlip", f, b, Th.S(68), Th.S(26));
            using (var f = new Font(Th.Ui, 8.5f)) using (var b = new SolidBrush(Th.Sub))
                g.DrawString("версия " + Updater.CurrentText, f, b, Th.S(70), Th.S(50));
        }

        void AddNav(string glyph, string text, Func<List<Control>> page)
        {
            var n = new NavItem(glyph, text);
            n.Click += (s, e) => Open(n);
            nav.Add(n); pages[n] = page;
        }

        public void ShowPage(string name)
        {
            var n = nav.FirstOrDefault(x => x.Text == name);
            if (n != null) Open(n);
        }

        void Open(NavItem n)
        {
            current = n;
            foreach (var x in nav) { x.Selected = x == n; x.Invalidate(); }
            title.Text = n.Text;
            updStatus = null; updBtn = null; updBar = null; journalHost = null;
            content.SuspendLayout();
            foreach (Control c in content.Controls.Cast<Control>().ToList()) { content.Controls.Remove(c); c.Dispose(); }
            content.AutoScrollPosition = new Point(0, 0);
            foreach (var c in pages[n]()) content.Controls.Add(c);
            LayoutPage();
            content.ResumeLayout();
        }

        void LayoutPage()
        {
            int w = content.ClientSize.Width - content.Padding.Horizontal;
            int y = content.Padding.Top + content.AutoScrollPosition.Y;
            foreach (Control c in content.Controls)
            {
                if (c is Card)
                {
                    int cy = Th.S(6);
                    foreach (Control r in c.Controls)
                    {
                        int h = r is Row ? ((Row)r).Measure(w - Th.S(6)) : (r.Tag is int ? (int)r.Tag : r.Height);
                        if (r is Row) r.SetBounds(Th.S(3), cy, w - Th.S(6), h);
                        else r.SetBounds(Th.S(18), cy, w - Th.S(36), h);
                        cy += h;
                    }
                    c.SetBounds(content.Padding.Left, y, w, cy + Th.S(6));
                }
                else if (c is Label && c.Tag as string == "h")
                {
                    c.SetBounds(content.Padding.Left + Th.S(2), y, w, Th.S(30));
                }
                else c.SetBounds(content.Padding.Left, y, Math.Min(w, c.Width), c.Height);
                y += c.Height + Th.S(12);
            }
        }

        // ---------------------------------------------------------------- помощники
        static Label Header(string text)
        {
            return new Label { Text = text, Tag = "h", AutoSize = false, Font = new Font(Th.Ui, 10f, FontStyle.Bold), ForeColor = Th.Text, BackColor = Th.Bg, TextAlign = ContentAlignment.BottomLeft };
        }

        static Card MakeCard(params Control[] rows)
        {
            var c = new Card();
            foreach (var r in rows) c.Controls.Add(r);
            return c;
        }

        Row ToggleRow(string glyph, string title, string desc, bool value, Action<bool> set)
        {
            var t = new Toggle { Checked = value };
            t.CheckedChanged += (s, e) => { set(t.Checked); S.Save(); app.RefreshTray(); };
            return new Row(glyph, title, desc, t);
        }

        Row ButtonRow(string glyph, string title, string desc, string button, Action click)
        {
            var b = new FlatBtn(button, false);
            b.Click += (s, e) => click();
            return new Row(glyph, title, desc, b);
        }

        // ---------------------------------------------------------------- страницы
        List<Control> PageHome()
        {
            var hero = new HeroPanel(app);
            var list = new List<Control> { hero };
            list.Add(Header("Поведение"));
            list.Add(MakeCard(
                ToggleRow("", "Автоматическое исправление", "Если слово набрано не в той раскладке («ghbdtn»), KeyFlip сотрёт его, напишет правильно («привет») и переключит язык.", S.AutoSwitch, v => { S.AutoSwitch = v; hero.Invalidate(); }),
                ToggleRow("", "Исправлять ДВе ЗАглавные", "Случайно зажатый Shift: «ПРивет» → «Привет».", S.FixTwoCaps, v => S.FixTwoCaps = v),
                ToggleRow("\uE8E9", "Исправлять случайный Caps Lock", "«пРИВЕТ» → «Привет», и Caps Lock выключается.", S.FixCapsLock, v => S.FixCapsLock = v),
                ToggleRow("\uE8E9", "ТЕКСТ С CAPS LOCK → обычный текст", "Слово, набранное с включённым Caps Lock, становится обычным («ПРИВЕТ» → «Привет» в начале предложения, иначе «привет»), а Caps Lock выключается. Чтобы писать капсом, держите Shift — такой текст не трогается. Отмена — клавишей исправления последнего слова.", S.FixAllCaps, v => S.FixAllCaps = v),
                ToggleRow("", "Звук при исправлении", "Короткий мягкий щелчок.", S.Sound, v => S.Sound = v),
                ToggleRow("", "Всплывающая подсказка", "Показывает у курсора, что именно было исправлено.", S.Popup, v => S.Popup = v),
                ToggleRow("\uE718", "Всегда показывать значок на панели задач", "Значок не прячется под стрелку ^ и остаётся на своём месте. Для этого KeyFlip работает из постоянной папки %LOCALAPPDATA%\\Programs\\KeyFlip: по пути к программе Windows запоминает место значка.", S.PinTray, v => { S.PinTray = v; if (v) TrayHome.Pin(); }),
                ToggleRow("", "Запускать вместе с Windows", null, App.AutostartEnabled, v => App.SetAutostart(v))));
            return list;
        }

        List<Control> PageLangs()
        {
            var list = new List<Control>();
            list.Add(Header("Раскладки"));
            var card = new Card();
            foreach (var lang in new[] { "en", "ru", "uk" })
            {
                var l = app.Switcher.Layouts.FirstOrDefault(x => x.Lang == lang);
                string name = lang == "en" ? "English" : lang == "ru" ? "Русский" : "Українська";
                string desc = l != null ? "Раскладка клавиатуры найдена в Windows" : "Клавиатура не найдена. Язык может быть добавлен без клавиатуры: «…» у языка → Параметры языка → Клавиатуры → Добавить клавиатуру";
                string lg = lang;
                var row = ToggleRow(null, name, desc, l != null && S.LangOn(lang), v => S.SetLang(lg, v));
                row.RightCtl.Enabled = l != null;
                row.Badge = lang == "uk" ? "UA" : lang.ToUpperInvariant();
                card.Controls.Add(row);
            }
            list.Add(card);
            string found = string.Join(",  ", app.Switcher.All.Select(x => (x.Lang == null ? "не поддерживается" : (x.Lang == "uk" ? "UA" : x.Lang.ToUpperInvariant())) + " (" + x.HklText + ")"));
            list.Add(MakeCard(new Row("\uE765", "Клавиатуры, которые видит KeyFlip", found.Length > 0 ? found : "Не найдено ни одной", null)));
            list.Add(Header("Русский и украинский"));
            list.Add(MakeCard(
                ToggleRow("", "Исправлять между русским и украинским", "Например, «привыт» → «привіт». Включайте, если пишете на обоих языках и часто путаете эти две раскладки. Если установлены обе, при исправлении с английского KeyFlip выбирает язык по словарю и по тому, на каком вы писали последним.", S.CyrToCyr, v => S.CyrToCyr = v),
                ButtonRow("", "Языки Windows", "Добавить или удалить раскладки клавиатуры.", "Открыть", () => { try { Process.Start("ms-settings:regionlanguage"); } catch { } })));
            return list;
        }

        List<Control> PageKeys()
        {
            var list = new List<Control>();
            list.Add(Header("Горячие клавиши"));
            var boxes = new List<HotkeyBox>();
            var getters = new List<Func<string>>();
            var setters = new List<Action<string>>();
            Func<string, string, string, Func<string>, Action<string>, Row> hkRow = (glyph, title, desc, get, set) =>
            {
                var box = new HotkeyBox { Value = Hotkey.Parse(get()) };
                boxes.Add(box); getters.Add(get); setters.Add(set);
                int me = boxes.Count - 1;
                box.ValueChanged += (o, e) =>
                {
                    var v = box.Value;
                    // одно сочетание — одно действие: снимаем его с других
                    for (int i = 0; i < boxes.Count; i++)
                        if (i != me && boxes[i].Value.Same(v))
                        {
                            boxes[i].Value = new Hotkey(); setters[i]("");
                            boxes[i].Warn("Сочетание отдано другому действию");
                        }
                    set(v.ToString());
                    S.Save();
                    app.Switcher.LoadHotkeys();
                    app.RefreshTray();
                };
                return new Row(glyph, title, desc, box);
            };
            list.Add(MakeCard(
                hkRow("\uE765", "Исправить последнее слово", "Повторное нажатие — следующая раскладка. Сразу после автоисправления — отмена, и слово запоминается как исключение.", () => S.HkLast, v => S.HkLast = v),
                hkRow("\uE8C8", "Исправить выделенный текст", "Выделите текст в любой программе и нажмите сочетание — текст будет переписан в другой раскладке.", () => S.HkSel, v => S.HkSel = v),
                hkRow("\uE8E9", "ТЕКСТ КАПСОМ → обычный текст", "«ПРИВЕТ, КАК ДЕЛА?» → «Привет, как дела?». Ещё раз — снова ЗАГЛАВНЫМИ. Без выделения меняется последнее слово.", () => S.HkCase, v => S.HkCase = v),
                hkRow("\uE8C1", "Включить или выключить автоисправление", "Удобно, например, перед вводом пароля или кода.", () => S.HkAuto, v => S.HkAuto = v)));

            var reset = new FlatBtn("Сбросить", false);
            reset.Click += (o, e) =>
            {
                S.HkLast = "Pause"; S.HkSel = "Shift+Pause"; S.HkCase = "Alt+Pause"; S.HkAuto = "";
                S.Save(); app.Switcher.LoadHotkeys(); app.RefreshTray();
                for (int i = 0; i < boxes.Count; i++) boxes[i].Value = Hotkey.Parse(getters[i]());
            };
            list.Add(MakeCard(new Row("\uE72C", "Сочетания по умолчанию", "Pause, Shift + Pause и Alt + Pause; переключение автоисправления — без сочетания.", reset)));

            list.Add(Header("Дополнительно"));
            var r3 = ToggleRow("\uE752", "Двойное нажатие Shift", "Ещё один способ исправить последнее слово — удобно на ноутбуках без клавиши Pause.", S.DoubleShift, v => S.DoubleShift = v);
            r3.Keys = new[] { "Shift", "Shift" };
            list.Add(MakeCard(r3));
            list.Add(Header("Как назначить"));
            list.Add(MakeCard(new Row("\uE946", "Нажмите на поле и затем нужное сочетание",
                "Можно использовать Ctrl, Alt, Shift и Win вместе с любой клавишей. Обычным буквам, цифрам и пробелу нужен Ctrl, Alt или Win, чтобы не мешать набору. Backspace или Del в поле — удалить сочетание, Esc — отмена, крестик — очистить. Автоисправление срабатывает на пробеле, Enter и Tab; в полях паролей и в программах-исключениях KeyFlip ничего не исправляет.", null)));
            return list;
        }

        List<Control> PageExclusions()
        {
            var list = new List<Control>();
            list.Add(Header("Программы"));
            var apps = Box(S.ExcludedApps.Replace(",", Environment.NewLine), Th.S(110));
            apps.TextChanged += (s, e) => { S.ExcludedApps = string.Join(",", apps.Lines.Select(x => x.Trim()).Where(x => x.Length > 0)); S.Save(); };
            var add = new FlatBtn("Добавить запущенную…", false);
            add.Click += (s, e) => PickProcess(add, apps);
            var appRow = new Row("", "Не работать в этих программах", "По одному имени на строку, например: game.exe. Удобно для игр и терминалов.", add);
            list.Add(MakeCard(appRow, Wrap(apps)));

            list.Add(Header("Игры"));
            list.Add(MakeCard(
                ToggleRow("\uE7FC", "Осторожно в полноэкранных играх", "В игре клавиши зажимают (W, A, S, D), нажимают вместе и вперемешку с мышью — такой ввод KeyFlip не трогает. Одиночные буквы с пробелом не исправляются, а слово, набранное с долгими паузами, — тоже. В чате, когда вы просто печатаете, исправление работает. Зажатые клавиши и аккорды KeyFlip пропускает в любой программе.", S.GameSafe, v => S.GameSafe = v),
                ToggleRow("\uE7FC", "Не работать в полноэкранных программах", "Полностью выключает KeyFlip, пока открыта игра или другое окно на весь экран, — и в чате тоже. Для игр в окне добавьте их в список программ выше.", S.GameOff, v => S.GameOff = v)));

            list.Add(Header("Слова"));
            var words = Box(string.Join(Environment.NewLine, S.Never.OrderBy(x => x)), Th.S(150));
            words.TextChanged += (s, e) =>
            {
                S.Never = new HashSet<string>(words.Lines.Select(x => Lexicon.Norm(x.Trim())).Where(x => x.Length > 0));
                S.Save();
            };
            list.Add(MakeCard(new Row("", "Никогда не исправлять", "Сюда автоматически попадают слова, исправление которых вы отменили клавишей Pause.", null), Wrap(words)));
            return list;
        }

        Control Wrap(TextBox tb)
        {
            var p = new BoxHost(tb);
            p.Tag = tb.Height + Th.S(22);
            return p;
        }

        static TextBox Box(string text, int h)
        {
            return new TextBox
            {
                Multiline = true, ScrollBars = ScrollBars.Vertical, Text = text, Height = h, BorderStyle = BorderStyle.None,
                BackColor = Th.Input, ForeColor = Th.Text, Font = new Font("Consolas", 10f)
            };
        }

        void PickProcess(Control anchor, TextBox target)
        {
            var menu = new ContextMenuStrip { Renderer = new MenuRenderer(), ShowImageMargin = false };
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
            {
                try { if (p.MainWindowHandle != IntPtr.Zero && p.Id != Process.GetCurrentProcess().Id) names.Add(p.ProcessName + ".exe"); }
                catch { }
            }
            foreach (var n in names)
            {
                string name = n;
                menu.Items.Add(name, null, (s, e) =>
                {
                    if (!target.Lines.Any(l => l.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)))
                        target.AppendText((target.Text.Length > 0 && !target.Text.EndsWith("\n") ? Environment.NewLine : "") + name + Environment.NewLine);
                });
            }
            if (names.Count == 0) menu.Items.Add("Нет открытых программ").Enabled = false;
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        List<Control> PageJournal()
        {
            var list = new List<Control>();
            var clear = new FlatBtn("Очистить", false);
            clear.Click += (s, e) => { app.Switcher.Journal.Clear(); Open(current); };
            list.Add(MakeCard(new Row("", "Последние исправления", "Всего автоматически исправлено слов: " + S.Fixed + ". Журнал хранится только в памяти и очищается при выходе.", clear)));
            journalHost = new JournalView(app.Switcher.Journal);
            list.Add(journalHost);
            return list;
        }

        void OnConverted(JournalEntry e)
        {
            if (journalHost != null) { ((JournalView)journalHost).Reload(); LayoutPage(); }
        }

        List<Control> PageAbout()
        {
            var list = new List<Control>();
            var about = new Row(null, "KeyFlip " + Updater.CurrentText, "Автоматический переключатель раскладки для английского, русского и украинского. Бесплатно и с открытым исходным кодом.", null);
            var gh = new FlatBtn("GitHub", false);
            gh.Click += (s, e) => { try { Process.Start(Updater.RepoUrl); } catch { } };
            about.RightCtl = gh; about.Controls.Add(gh);
            list.Add(MakeCard(about));

            list.Add(Header("Обновления"));
            updBtn = new FlatBtn("Проверить обновления", true);
            updBtn.Click += (s, e) => app.CheckUpdates(true);
            var row = new Row("", "Обновления", "Текущая версия: " + Updater.CurrentText, updBtn);
            updStatus = new Label { AutoSize = false, Height = Th.S(22), ForeColor = Th.Sub, BackColor = Th.Card, Font = new Font(Th.Ui, 9f) };
            updBar = new Progress { Visible = false };
            var statusHost = new Panel { BackColor = Th.Card, Height = Th.S(40) };
            statusHost.Controls.Add(updStatus); statusHost.Controls.Add(updBar);
            statusHost.Resize += (s, e) =>
            {
                updStatus.SetBounds(Th.S(41), 0, statusHost.Width - Th.S(41), Th.S(22));
                updBar.SetBounds(Th.S(41), Th.S(24), statusHost.Width - Th.S(60), Th.S(6));
            };
            list.Add(MakeCard(row,
                statusHost,
                ToggleRow("", "Проверять обновления автоматически", "При запуске и раз в сутки. Обновление ставится только после вашего подтверждения.", S.AutoUpdate, v => S.AutoUpdate = v)));
            SetUpdateStatus(app.UpdateStatus, -1);
            return list;
        }

        public void SetUpdateStatus(string text, int progress)
        {
            if (updStatus == null || updStatus.IsDisposed) return;
            updStatus.Text = text ?? "";
            updBar.Visible = progress >= 0;
            if (progress >= 0) updBar.Value = progress;
            updBtn.Enabled = !app.UpdateBusy;
        }
    }

    class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }
    }

    class BoxHost : Panel
    {
        readonly TextBox tb;
        public BoxHost(TextBox t)
        {
            tb = t; BackColor = Th.Card; DoubleBuffered = true;
            Controls.Add(t);
        }
        protected override void OnResize(EventArgs e)
        {
            tb.SetBounds(Th.S(12), Th.S(8), Width - Th.S(24), Height - Th.S(22));
            Invalidate(); base.OnResize(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            var r = new RectangleF(Th.S(2), 0.5f, Width - Th.S(4), Height - Th.S(12));
            using (var p = Th.Round(r, Th.S(7)))
            {
                using (var b = new SolidBrush(Th.Input)) g.FillPath(b, p);
                using (var pen = new Pen(Th.Border)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>Большой блок на главной странице: статус и счётчик.</summary>
    class HeroPanel : Control
    {
        readonly App app;
        readonly Timer t = new Timer { Interval = 500 };
        public HeroPanel(App a)
        {
            app = a;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Th.S(132); Width = Th.S(2000); Cursor = Cursors.Hand;
            t.Tick += (s, e) => Invalidate(); t.Start();
            Click += (s, e) =>
            {
                app.S.AutoSwitch = !app.S.AutoSwitch; app.S.Save(); app.RefreshTray(); Invalidate();
            };
        }
        protected override void Dispose(bool disposing) { if (disposing) t.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g); g.Clear(Th.Bg);
            bool on = app.S.AutoSwitch;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color a = on ? Th.Accent : Color.FromArgb(0x8A, 0x8A, 0x92);
            Color b2 = on ? Th.Mix(Th.Accent, Color.FromArgb(0xB0, 0x6A, 0xF5), 0.75f) : Color.FromArgb(0x6A, 0x6A, 0x72);
            using (var p = Th.Round(r, Th.S(14)))
            using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(r, a, b2, 20f))
                g.FillPath(br, p);
            // декоративные круги
            using (var br = new SolidBrush(Color.FromArgb(28, 255, 255, 255)))
            {
                g.SetClip(Th.Round(r, Th.S(14)));
                g.FillEllipse(br, Width - Th.S(170), -Th.S(60), Th.S(220), Th.S(220));
                g.FillEllipse(br, Width - Th.S(90), Th.S(50), Th.S(140), Th.S(140));
                g.ResetClip();
            }
            using (var f = new Font(Th.Ui, 17f, FontStyle.Bold))
                g.DrawString(on ? "KeyFlip следит за раскладкой" : "Автоисправление выключено", f, Brushes.White, Th.S(26), Th.S(22));
            using (var f = new Font(Th.Ui, 9.5f))
            using (var br = new SolidBrush(Color.FromArgb(225, 255, 255, 255)))
                g.DrawString(on ? "Пишите как обычно — слова не в той раскладке исправятся сами.  Нажмите, чтобы выключить."
                                : "Работают только горячие клавиши.  Нажмите, чтобы включить.", f, br, new RectangleF(Th.S(27), Th.S(58), Width - Th.S(200), Th.S(40)));
            using (var f = new Font(Th.Ui, 9f, FontStyle.Bold))
            using (var br = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                g.DrawString("Исправлено слов: " + app.S.Fixed, f, br, Th.S(27), Th.S(96));
            // текущая раскладка
            var cur = app.CurrentCode();
            float bw = Th.S(64), bh = Th.S(44);
            var br2 = new RectangleF(Width - bw - Th.S(30), (Height - bh) / 2, bw, bh);
            using (var p = Th.Round(new RectangleF(br2.X - 4, br2.Y - 4, br2.Width + 8, br2.Height + 8), Th.S(12)))
            using (var b = new SolidBrush(Color.FromArgb(60, 255, 255, 255))) g.FillPath(b, p);
            Th.DrawBadge(g, br2, cur ?? "··", Th.S(20), false);
        }
    }

    /// <summary>Список последних исправлений.</summary>
    class JournalView : Panel
    {
        readonly List<JournalEntry> items;
        public JournalView(List<JournalEntry> list)
        {
            items = list; DoubleBuffered = true; BackColor = Th.Bg;
            SetStyle(ControlStyles.ResizeRedraw, true);
            Reload();
        }
        public void Reload() { Height = Math.Max(Th.S(120), Math.Min(items.Count, 100) * Th.S(46) + Th.S(4)); Width = Th.S(2000); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Th.Smooth(g);
            if (items.Count == 0)
            {
                using (var f = new Font(Th.Ui, 10f)) using (var b = new SolidBrush(Th.Sub))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("Пока ничего не исправлено.\nПопробуйте написать «ghbdtn» и нажать пробел.", f, b, new RectangleF(0, 0, Width, Height), sf);
                return;
            }
            int y = 0;
            using (var ft = new Font(Th.Ui, 10.5f)) using (var fs = new Font(Th.Ui, 8.5f))
            using (var bt = new SolidBrush(Th.Text)) using (var bs = new SolidBrush(Th.Sub))
                foreach (var it in items)
                {
                    var r = new RectangleF(0.5f, y + 0.5f, Width - 1.5f, Th.S(40));
                    using (var p = Th.Round(r, Th.S(8)))
                    {
                        using (var b = new SolidBrush(Th.Card)) g.FillPath(b, p);
                        using (var pen = new Pen(Th.Border)) g.DrawPath(pen, p);
                    }
                    Th.DrawBadge(g, new RectangleF(Th.S(14), y + Th.S(10), Th.S(28), Th.S(20)), it.Lang, Th.S(10), false);
                    float x = Th.S(54);
                    g.DrawString(it.From, ft, bs, x, y + Th.S(9));
                    x += g.MeasureString(it.From, ft).Width + Th.S(4);
                    g.DrawString("→", ft, bs, x, y + Th.S(9));
                    x += Th.S(24);
                    using (var fb = new Font(Th.Ui, 10.5f, FontStyle.Bold)) g.DrawString(it.To, fb, bt, x, y + Th.S(9));
                    string meta = it.Time.ToString("HH:mm:ss") + (it.Auto ? "  ·  авто" : "  ·  вручную");
                    var ms = g.MeasureString(meta, fs);
                    g.DrawString(meta, fs, bs, Width - ms.Width - Th.S(14), y + Th.S(12));
                    y += Th.S(46);
                }
        }
    }
}
