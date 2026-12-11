// KeyFlip — настройки и перехват клавиатуры.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace KeyFlip
{
    class Settings
    {
        public bool AutoSwitch = true;
        public bool CyrToCyr = false;      // переключать между русским и украинским
        public bool FixTwoCaps = true;     // ДВе заглавные -> Две заглавные
        public bool FixCapsLock = true;    // пРИВЕТ -> Привет и выключить Caps Lock
        public bool PauseKey = true;       // Pause — последнее слово, Shift+Pause — выделение
        public bool DoubleShift = false;   // двойной Shift — последнее слово
        public bool Sound = true;
        public bool Popup = true;
        public bool AutoUpdate = true;
        public string Langs = "en,ru,uk";
        public string ExcludedApps = "";
        public int Fixed = 0;
        public string SkipVersion = "";
        public HashSet<string> Never = new HashSet<string>();

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyFlip"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }
        static string NeverPath { get { return Path.Combine(Dir, "never.txt"); } }

        public bool LangOn(string lang) { return ("," + Langs + ",").Contains("," + lang + ","); }
        public void SetLang(string lang, bool on)
        {
            var l = Langs.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            l.Remove(lang);
            if (on) l.Add(lang);
            Langs = string.Join(",", l);
        }

        public IEnumerable<string> ExcludedList()
        {
            return ExcludedApps.Split(new[] { ',', ';', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim().ToLowerInvariant().Replace(".exe", ""));
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        int i = line.IndexOf('=');
                        if (i <= 0) continue;
                        string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                        bool b = v == "1";
                        switch (k)
                        {
                            case "AutoSwitch": s.AutoSwitch = b; break;
                            case "CyrToCyr": s.CyrToCyr = b; break;
                            case "FixTwoCaps": s.FixTwoCaps = b; break;
                            case "FixCapsLock": s.FixCapsLock = b; break;
                            case "PauseKey": s.PauseKey = b; break;
                            case "DoubleShift": s.DoubleShift = b; break;
                            case "Sound": s.Sound = b; break;
                            case "Popup": s.Popup = b; break;
                            case "AutoUpdate": s.AutoUpdate = b; break;
                            case "Langs": s.Langs = v; break;
                            case "ExcludedApps": s.ExcludedApps = v; break;
                            case "Fixed": int.TryParse(v, out s.Fixed); break;
                            case "SkipVersion": s.SkipVersion = v; break;
                        }
                    }
                if (File.Exists(NeverPath))
                    foreach (var w in File.ReadAllLines(NeverPath))
                        if (w.Trim().Length > 0) s.Never.Add(Lexicon.Norm(w.Trim()));
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                Func<bool, string> B = x => x ? "1" : "0";
                File.WriteAllLines(FilePath, new[] {
                    "AutoSwitch=" + B(AutoSwitch), "CyrToCyr=" + B(CyrToCyr), "FixTwoCaps=" + B(FixTwoCaps), "FixCapsLock=" + B(FixCapsLock),
                    "PauseKey=" + B(PauseKey), "DoubleShift=" + B(DoubleShift), "Sound=" + B(Sound),
                    "Popup=" + B(Popup), "AutoUpdate=" + B(AutoUpdate), "Langs=" + Langs,
                    "ExcludedApps=" + ExcludedApps.Replace("\r", "").Replace("\n", ","), "Fixed=" + Fixed,
                    "SkipVersion=" + SkipVersion });
                File.WriteAllLines(NeverPath, Never.OrderBy(x => x).ToArray());
            }
            catch { }
        }
    }

    class JournalEntry
    {
        public DateTime Time;
        public string From, To, Lang;
        public bool Auto;
    }

    /// <summary>Глобальный перехват клавиатуры и исправление раскладки.</summary>
    class Switcher : IDisposable
    {
        const int VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12,
                  VK_PAUSE = 0x13, VK_CAPITAL = 0x14, VK_SPACE = 0x20, VK_LWIN = 0x5B, VK_RWIN = 0x5C,
                  VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2;

        readonly Settings S;
        readonly Control ui;
        public List<Layout> All = new List<Layout>();      // все раскладки Windows
        public List<Layout> Layouts = new List<Layout>();  // по одной на язык: en / ru / uk
        public readonly List<JournalEntry> Journal = new List<JournalEntry>();
        public event Action<JournalEntry> Converted;

        IntPtr kbHook, msHook;
        readonly Native.HookProc kbProc, msProc; // держим ссылки, чтобы GC не собрал делегаты

        List<Stroke> cur = new List<Stroke>();
        List<Stroke> lastKeys;
        Layout lastShown, lastOrig;
        string lastTrail = "";
        bool lastValid, lastAuto;
        string preferCyr = "ru";
        IntPtr lastHwnd;
        bool excluded;
        bool shiftClean; int shiftTaps; DateTime shiftTime;
        bool lShift, rShift, capsDown;       // состояние, отслеживаемое по событиям хука
        bool capsOn = Native.CapsOn();
        bool ShiftHeld { get { return lShift || rShift; } }
        bool busy;
        public bool Paused;

        public Switcher(Settings s, Control uiInvoker)
        {
            S = s; ui = uiInvoker;
            RefreshLayouts();
            kbProc = KbProc; msProc = MsProc;
            IntPtr mod = Native.GetModuleHandle(null);
            kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, mod, 0);
            msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, mod, 0);
        }

        public void Dispose()
        {
            if (kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(kbHook);
            if (msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(msHook);
            kbHook = msHook = IntPtr.Zero;
        }

        public void RefreshLayouts()
        {
            All = Layout.Installed();
            var uniq = new List<Layout>();
            foreach (var l in All)
                if (l.Lang != null && !uniq.Any(u => u.Lang == l.Lang)) uniq.Add(l);
            Layouts = uniq;
            if (Layouts.Any(l => l.Lang == "ru")) preferCyr = "ru";
            else if (Layouts.Any(l => l.Lang == "uk")) preferCyr = "uk";
        }

        public List<Layout> Enabled { get { return Layouts.Where(l => S.LangOn(l.Lang)).ToList(); } }

        public Layout Find(IntPtr hkl)
        {
            foreach (var l in All) if (l.Hkl == hkl) return l.Lang != null ? l : null;
            string lang = Layout.LangOf(hkl);
            foreach (var l in Layouts) if (l.Lang == lang) return l;
            return null;
        }

        void ResetAll() { cur.Clear(); lastValid = false; lastAuto = false; }

        bool IsExcluded(IntPtr hwnd)
        {
            try
            {
                uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == (uint)Process.GetCurrentProcess().Id) return true;
                string name = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant();
                return S.ExcludedList().Contains(name);
            }
            catch { return false; }
        }

        // ---------------------------------------------------------------- хуки
        IntPtr MsProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int m = (int)wParam;
                if (m == Native.WM_LBUTTONDOWN || m == Native.WM_RBUTTONDOWN || m == Native.WM_MBUTTONDOWN || m == Native.WM_XBUTTONDOWN)
                { ResetAll(); shiftTaps = 0; }
            }
            return Native.CallNextHookEx(msHook, nCode, wParam, lParam);
        }

        IntPtr KbProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var k = (Native.KBDLLHOOKSTRUCT)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                if (k.dwExtraInfo != Native.Magic)
                {
                    int m = (int)wParam;
                    bool handled = false;
                    try
                    {
                        if (m == Native.WM_KEYDOWN || m == Native.WM_SYSKEYDOWN) handled = KeyDown((int)k.vkCode);
                        else if (m == Native.WM_KEYUP || m == Native.WM_SYSKEYUP) KeyUp((int)k.vkCode);
                    }
                    catch { ResetAll(); }
                    if (handled) return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(kbHook, nCode, wParam, lParam);
        }

        static bool IsModifier(int vk)
        {
            return vk == VK_SHIFT || vk == VK_CONTROL || vk == VK_MENU || vk == VK_CAPITAL || vk == VK_LWIN || vk == VK_RWIN
                || (vk >= 0xA0 && vk <= 0xA5);
        }

        void KeyUp(int vk)
        {
            if (vk == VK_LSHIFT) lShift = false;
            else if (vk == VK_RSHIFT) rShift = false;
            else if (vk == VK_SHIFT) lShift = rShift = false;
            else if (vk == VK_CAPITAL) capsDown = false;
            if (!S.DoubleShift || Paused) return;
            if (vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT)
            {
                if (!shiftClean) { shiftTaps = 0; return; }
                var now = DateTime.Now;
                if (shiftTaps == 1 && (now - shiftTime).TotalMilliseconds < 450)
                {
                    shiftTaps = 0;
                    ConvertLast();
                }
                else { shiftTaps = 1; shiftTime = now; }
            }
        }

        bool KeyDown(int vk)
        {
            if (vk == VK_LSHIFT) lShift = true;
            else if (vk == VK_RSHIFT) rShift = true;
            else if (vk == VK_SHIFT) lShift = true;
            else if (vk == VK_CAPITAL && !capsDown) { capsDown = true; capsOn = !capsOn; }
            if (busy) return false;
            if (vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT)
            {
                if (!shiftClean) shiftClean = !Native.IsDown(VK_CONTROL) && !Native.IsDown(VK_MENU);
                return false;
            }
            shiftClean = false;
            if (!IsModifier(vk)) shiftTaps = 0;

            IntPtr hwnd = Native.GetForegroundWindow();
            if (hwnd != lastHwnd) { ResetAll(); lastHwnd = hwnd; excluded = IsExcluded(hwnd); }
            if (Paused || excluded) return false;

            if (vk == VK_PAUSE && S.PauseKey)
            {
                if (Native.IsDown(VK_MENU)) { ReleaseAlt(); ui.BeginInvoke(new Action(ChangeCaseSelection)); }
                else if (ShiftHeld || Native.IsDown(VK_SHIFT)) ui.BeginInvoke(new Action(ConvertSelection));
                else ConvertLast();
                return true;
            }
            if (IsModifier(vk)) return false;
            if (Native.IsDown(VK_CONTROL) || Native.IsDown(VK_MENU) || Native.IsDown(VK_LWIN) || Native.IsDown(VK_RWIN))
            { ResetAll(); return false; }

            if (vk == VK_BACK)
            {
                if (cur.Count > 0) cur.RemoveAt(cur.Count - 1);
                else if (lastValid && lastTrail.Length > 0) lastTrail = lastTrail.Substring(1);
                else ResetAll();
                lastAuto = false;
                return false;
            }

            Layout L = Find(Native.CurrentLayout());
            if (vk == VK_SPACE || vk == VK_RETURN || vk == VK_TAB)
            {
                bool sup = false;
                if (cur.Count > 0) sup = FinishWord(vk, L);
                else if (lastValid && vk == VK_SPACE) { lastTrail += " "; if (lastTrail.Length > 3) ResetAll(); }
                if (vk != VK_SPACE) lastValid = false;
                return sup;
            }
            if (L == null) { ResetAll(); return false; }

            var st = new Stroke(vk, ShiftHeld || Native.IsDown(VK_SHIFT), capsOn);
            if (L.Char(st) == '\0') { ResetAll(); return false; }
            if (cur.Count == 0) { lastValid = false; lastAuto = false; }
            cur.Add(st);
            if (cur.Count > 40) ResetAll();
            return false;
        }

        // ---------------------------------------------------------------- исправление
        bool FinishWord(int vk, Layout L)
        {
            var keys = cur; cur = new List<Stroke>();
            lastKeys = keys; lastShown = L; lastOrig = L; lastAuto = false;
            lastTrail = vk == VK_SPACE ? " " : ""; lastValid = L != null;
            if (L == null) return false;

            Layout target = null;
            var enabled = Enabled;
            if (S.AutoSwitch && Lexicon.Loaded && enabled.Any(x => x.Lang == L.Lang))
                target = Detector.Decide(keys, L, enabled, preferCyr, S.CyrToCyr, S.Never);
            if (target == null && L.Lang != "en") preferCyr = L.Lang;

            Layout shown = target ?? L;
            string oldText = L.Render(keys), newText = shown.Render(keys);
            string cased = CaseFix.Word(newText, shown.Lang, S.FixTwoCaps, S.FixCapsLock);
            bool capsAccident = cased != null && keys.Count > 0 && keys[0].Caps && S.FixCapsLock
                                && char.IsLower(Detector.Core(newText).FirstOrDefault());
            if (cased != null) { newText = cased; SetCase(keys, shown, newText); }
            if (target == null && cased == null) return false;
            if (Native.FocusIsPassword()) return false;

            Replace(oldText.Length, newText, vk);
            if (capsAccident) TurnOffCaps();
            if (target != null) SwitchTo(target);
            lastShown = shown; lastAuto = target != null;
            if (vk != VK_SPACE) lastValid = false;
            if (target != null && target.Lang != "en") preferCyr = target.Lang;
            Report(oldText, newText, shown, true);
            return true;
        }

        /// <summary>Подгоняет Shift у нажатий под исправленный регистр, чтобы Pause потом работал верно.</summary>
        static void SetCase(List<Stroke> keys, Layout l, string text)
        {
            int j = 0;
            for (int i = 0; i < keys.Count && j < text.Length; i++)
            {
                char c = l.Char(keys[i]);
                if (c == '\0') continue;
                char want = text[j++];
                if (c != want && char.ToLowerInvariant(c) == char.ToLowerInvariant(want))
                {
                    var st = keys[i]; st.Shift = !st.Shift; keys[i] = st;
                }
            }
        }

        void TurnOffCaps()
        {
            var inp = new List<Native.INPUT>();
            Native.AddTap(inp, VK_CAPITAL);
            Native.Send(inp);
            capsOn = false;
        }

        /// <summary>Отпускает Alt так, чтобы в программе не открылось меню.</summary>
        void ReleaseAlt()
        {
            var inp = new List<Native.INPUT>();
            Native.AddTap(inp, 0xE8); // неназначенная клавиша — гасит «одиночный Alt»
            if (Native.IsDown(0xA4)) Native.AddVk(inp, 0xA4, true);
            if (Native.IsDown(0xA5)) Native.AddVk(inp, 0xA5, true);
            Native.Send(inp);
        }

        void Replace(int erase, string text, int vk)
        {
            var inp = new List<Native.INPUT>();
            bool shift = Native.IsDown(VK_SHIFT);
            if (shift) { Native.AddVk(inp, VK_LSHIFT, true); Native.AddVk(inp, VK_RSHIFT, true); }
            for (int i = 0; i < erase; i++) Native.AddTap(inp, VK_BACK);
            Native.AddText(inp, text);
            if (vk == VK_SPACE) Native.AddText(inp, " ");
            else if (vk != 0)
            {
                if (shift) Native.AddVk(inp, VK_LSHIFT, false);
                Native.AddTap(inp, vk);
                if (shift) Native.AddVk(inp, VK_LSHIFT, true);
            }
            Native.Send(inp);
        }

        void SwitchTo(Layout l)
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            Native.PostMessage(hwnd, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, l.Hkl);
        }

        void Report(string from, string to, Layout target, bool auto)
        {
            if (auto) S.Fixed++;
            var e = new JournalEntry { Time = DateTime.Now, From = from, To = to, Lang = target != null ? target.Code : "Aa", Auto = auto };
            Journal.Insert(0, e);
            if (Journal.Count > 100) Journal.RemoveAt(Journal.Count - 1);
            ui.BeginInvoke(new Action(() => { if (Converted != null) Converted(e); }));
        }

        /// <summary>Pause / двойной Shift: переделать последнее слово (повторно — следующая раскладка).</summary>
        public void ConvertLast()
        {
            if (Paused) return;
            Layout L = Find(Native.CurrentLayout());
            if (cur.Count > 0 && L != null)
            {
                lastKeys = cur; cur = new List<Stroke>();
                lastShown = L; lastOrig = L; lastTrail = ""; lastValid = true; lastAuto = false;
            }
            if (!lastValid || lastKeys == null || lastShown == null) return;

            var enabled = Enabled;
            if (enabled.Count < 2) enabled = Layouts;
            if (enabled.Count < 2) return;
            Layout target;
            string shownText = lastShown.Render(lastKeys);
            if (lastAuto)
            {
                target = lastOrig;   // отмена автоисправления — и запоминаем слово
                S.Never.Add(Lexicon.Norm(Detector.Core(lastOrig.Render(lastKeys))));
                S.Save();
                lastAuto = false;
            }
            else
            {
                int idx = enabled.FindIndex(x => x.Lang == lastShown.Lang);
                target = null;
                for (int i = 1; i <= enabled.Count; i++)
                {
                    var c = enabled[(Math.Max(idx, 0) + i) % enabled.Count];
                    if (c.Lang != lastShown.Lang && c.Render(lastKeys) != shownText) { target = c; break; }
                }
                if (target == null) return;
            }
            string newText = target.Render(lastKeys);
            busy = true;
            try { Replace(shownText.Length + lastTrail.Length, newText + lastTrail, 0); }
            finally { busy = false; }
            SwitchTo(target);
            lastShown = target;
            if (target.Lang != "en") preferCyr = target.Lang;
            Report(shownText, newText, target, false);
        }

        /// <summary>Меняет регистр последнего слова (если ничего не выделено).</summary>
        void ChangeCaseLast()
        {
            Layout L = Find(Native.CurrentLayout());
            if (cur.Count > 0 && L != null)
            {
                lastKeys = cur; cur = new List<Stroke>();
                lastShown = L; lastOrig = L; lastTrail = ""; lastValid = true; lastAuto = false;
            }
            if (!lastValid || lastKeys == null || lastShown == null) return;
            string shownText = lastShown.Render(lastKeys);
            string res = CaseFix.Toggle(shownText);
            if (res == shownText) return;
            SetCase(lastKeys, lastShown, res);
            Replace(shownText.Length + lastTrail.Length, res + lastTrail, 0);
            if (capsOn && CaseFix.IsAllUpper(shownText)) TurnOffCaps();
            Report(shownText, res, lastShown, false);
        }

        /// <summary>Shift+Pause: переделать выделенный текст через буфер обмена.</summary>
        public void ConvertSelection() { TransformSelection(false); }

        /// <summary>Alt+Pause: ТЕКСТ КАПСОМ ↔ обычный текст (выделение или последнее слово).</summary>
        public void ChangeCaseSelection() { TransformSelection(true); }

        void TransformSelection(bool caseOnly)
        {
            if (Paused) return;
            if (!caseOnly && Layouts.Count < 2) return;
            busy = true;
            IDataObject backup = null;
            try
            {
                try { backup = CloneClipboard(); } catch { }
                uint seq = Native.GetClipboardSequenceNumber();
                var inp = new List<Native.INPUT>();
                if (Native.IsDown(VK_LSHIFT)) Native.AddVk(inp, VK_LSHIFT, true);
                if (Native.IsDown(VK_RSHIFT)) Native.AddVk(inp, VK_RSHIFT, true);
                Native.AddVk(inp, VK_LCONTROL, false); Native.AddTap(inp, 0x43); Native.AddVk(inp, VK_LCONTROL, true);
                Native.Send(inp);
                var sw = Stopwatch.StartNew();
                while (Native.GetClipboardSequenceNumber() == seq && sw.ElapsedMilliseconds < 600) { Application.DoEvents(); Thread.Sleep(15); }
                if (Native.GetClipboardSequenceNumber() == seq)
                {
                    if (caseOnly) { busy = false; ChangeCaseLast(); }
                    return;
                }
                string text = null;
                for (int i = 0; i < 5 && text == null; i++) { try { text = Clipboard.GetText(); } catch { Thread.Sleep(30); } }
                if (string.IsNullOrEmpty(text)) return;

                Layout target = null;
                string res = caseOnly ? CaseFix.Toggle(text) : ConvertText(text, out target);
                if (res == null || res == text) { Restore(backup); return; }
                for (int i = 0; i < 5; i++) { try { Clipboard.SetText(res); break; } catch { Thread.Sleep(30); } }
                inp.Clear();
                Native.AddVk(inp, VK_LCONTROL, false); Native.AddTap(inp, 0x56); Native.AddVk(inp, VK_LCONTROL, true);
                Native.Send(inp);
                if (target != null) SwitchTo(target);
                if (caseOnly && capsOn && CaseFix.IsAllUpper(text)) TurnOffCaps();
                ResetAll();
                Report(Shorten(text), Shorten(res), target ?? Find(Native.CurrentLayout()) ?? Layouts.FirstOrDefault(), false);
                var t = new System.Windows.Forms.Timer { Interval = 500 };
                t.Tick += (s, e) => { t.Stop(); t.Dispose(); Restore(backup); };
                t.Start();
            }
            catch { }
            finally { busy = false; }
        }

        static string Shorten(string s)
        {
            s = s.Replace("\r", "").Replace("\n", " ");
            return s.Length > 40 ? s.Substring(0, 39) + "…" : s;
        }

        static IDataObject CloneClipboard()
        {
            var src = Clipboard.GetDataObject();
            if (src == null) return null;
            var copy = new DataObject();
            foreach (var f in src.GetFormats(false))
            {
                try { var d = src.GetData(f, false); if (d != null) copy.SetData(f, false, d); } catch { }
            }
            return copy;
        }

        static void Restore(IDataObject backup)
        {
            if (backup == null) return;
            for (int i = 0; i < 5; i++) { try { Clipboard.SetDataObject(backup, true); return; } catch { Thread.Sleep(40); } }
        }

        /// <summary>Перекодирует текст в другую раскладку, выбирая её по словарю.</summary>
        public string ConvertText(string text, out Layout target)
        {
            target = null;
            int lat = 0, cyr = 0;
            foreach (char c in text)
            {
                if (c < 128 && char.IsLetter(c)) lat++;
                else if (c >= 0x400 && c <= 0x4FF) cyr++;
            }
            Layout en = Layouts.FirstOrDefault(l => l.Lang == "en");
            var cyrs = Layouts.Where(l => l.Lang != "en").ToList();
            if (en == null || cyrs.Count == 0) return null;

            if (lat >= cyr)
            {
                string best = null; double bestScore = double.MinValue;
                foreach (var t in cyrs)
                {
                    string r = Map(text, en, t);
                    double sc = Detector.TextScore(r, t.Lang) + (t.Lang == preferCyr ? 0.5 : 0);
                    if (sc > bestScore) { bestScore = sc; best = r; target = t; }
                }
                return best;
            }
            Layout source = null;
            if (text.IndexOfAny("іїєґІЇЄҐ".ToCharArray()) >= 0) source = cyrs.FirstOrDefault(l => l.Lang == "uk");
            if (source == null && text.IndexOfAny("ыэъёЫЭЪЁ".ToCharArray()) >= 0) source = cyrs.FirstOrDefault(l => l.Lang == "ru");
            if (source == null) source = cyrs.FirstOrDefault(l => l.Lang == preferCyr) ?? cyrs[0];
            target = en;
            return Map(text, source, en);
        }

        static string Map(string text, Layout from, Layout to)
        {
            var sb = new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
            {
                Stroke s; char r;
                if (c != ' ' && from.Find(c, out s) && (r = to.Char(s)) != '\0') sb.Append(r);
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
