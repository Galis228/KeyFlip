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
        public bool FixAllCaps = true;     // ПРИВЕТ, набранное с Caps Lock -> привет / Привет
        public string HkLast = "Pause";        // исправить последнее слово
        public string HkSel = "Shift+Pause";   // исправить выделенный текст
        public string HkCase = "Alt+Pause";    // КАПС ↔ обычный текст
        public string HkAuto = "";             // включить/выключить автоисправление
        public bool DoubleShift = false;   // двойной Shift — последнее слово
        public bool Sound = true;
        public bool Popup = true;
        public bool PinTray = true;        // держать значок на панели задач (Windows 11)
        public bool GameSafe = true;       // в полноэкранных играх исправлять только похожее на набор текста
        public bool GameOff = false;       // совсем не работать в полноэкранных программах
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
            bool pauseOff = false, sawHk = false;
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
                            case "FixAllCaps": s.FixAllCaps = b; break;
                            case "PauseKey": if (!b) pauseOff = true; break;
                            case "HkLast": s.HkLast = v; sawHk = true; break;
                            case "HkSel": s.HkSel = v; sawHk = true; break;
                            case "HkCase": s.HkCase = v; sawHk = true; break;
                            case "HkAuto": s.HkAuto = v; sawHk = true; break;
                            case "DoubleShift": s.DoubleShift = b; break;
                            case "Sound": s.Sound = b; break;
                            case "Popup": s.Popup = b; break;
                            case "PinTray": s.PinTray = b; break;
                            case "GameSafe": s.GameSafe = b; break;
                            case "GameOff": s.GameOff = b; break;
                            case "AutoUpdate": s.AutoUpdate = b; break;
                            case "Langs": s.Langs = v; break;
                            case "ExcludedApps": s.ExcludedApps = v; break;
                            case "Fixed": int.TryParse(v, out s.Fixed); break;
                            case "SkipVersion": s.SkipVersion = v; break;
                        }
                    }
                if (pauseOff && !sawHk) s.HkLast = s.HkSel = s.HkCase = "";   // настройки версии 1.0/1.1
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
                    "AutoSwitch=" + B(AutoSwitch), "CyrToCyr=" + B(CyrToCyr), "FixTwoCaps=" + B(FixTwoCaps), "FixCapsLock=" + B(FixCapsLock), "FixAllCaps=" + B(FixAllCaps),
                    "HkLast=" + HkLast, "HkSel=" + HkSel, "HkCase=" + HkCase, "HkAuto=" + HkAuto, "DoubleShift=" + B(DoubleShift), "Sound=" + B(Sound),
                    "Popup=" + B(Popup), "PinTray=" + B(PinTray), "GameSafe=" + B(GameSafe), "GameOff=" + B(GameOff), "AutoUpdate=" + B(AutoUpdate), "Langs=" + Langs,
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
        public event Action<string, bool> Notice;
        Hotkey hkLast = new Hotkey(), hkSel = new Hotkey(), hkCase = new Hotkey(), hkAuto = new Hotkey();

        /// <summary>Перечитать сочетания из настроек (после изменения в окне настроек).</summary>
        public void LoadHotkeys()
        {
            hkLast = Hotkey.Parse(S.HkLast); hkSel = Hotkey.Parse(S.HkSel);
            hkCase = Hotkey.Parse(S.HkCase); hkAuto = Hotkey.Parse(S.HkAuto);
        }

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

        // Игры: клавиши там зажимают (W, A, S, D), жмут аккордами и вперемешку с мышью.
        // Такой ввод — не текст: слово «портится» и не исправляется до следующего пробела/Enter/щелчка.
        readonly Dictionary<int, int> downAt = new Dictionary<int, int>();   // vk -> время нажатия, мс
        bool spoiled;                // текущее «слово» — не набор текста
        bool fullscreen;             // активное окно — на весь экран (игра)
        int lastKeyAt, mouseMoves, mouseX, mouseY;
        const int HoldMs = 350, ChordMs = 200, HeldAtEndMs = 150, GapMs = 1500, MouseMovesMax = 6;
        public static Func<int> Clock = () => Environment.TickCount;
        bool Strict { get { return fullscreen && S.GameSafe; } }

        public Switcher(Settings s, Control uiInvoker)
        {
            S = s; ui = uiInvoker;
            RefreshLayouts();
            LoadHotkeys();
            kbProc = KbProc; msProc = MsProc;
            IntPtr mod = Native.GetModuleHandle(null);
            kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, mod, 0);
            msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, mod, 0);
        }

        /// <summary>Для тестов: без хуков, с заданными раскладками.</summary>
        public Switcher(Settings s, List<Layout> layouts)
        {
            S = s; All = layouts; Layouts = layouts;
            LoadHotkeys();
        }
        public Layout SwitchedTo;

        /// <summary>Для тестов: слово из нажатий, затем разделитель vk.</summary>
        public bool TestWord(List<Stroke> keys, Layout l, int vk) { BeginWord(); cur = keys; return FinishWord(vk, l); }
        public bool TestCapsOn { get { return capsOn; } set { capsOn = value; } }
        public void TestPause() { ConvertLast(); }
        public bool TestKey(int vk, bool down) { if (down) return KeyDown(vk); KeyUp(vk); return false; }
        public Layout TestCurrent;
        public bool TestFullscreen { get { return fullscreen; } set { fullscreen = value; } }
        public void TestMouseMove(int x, int y) { MouseMove(x, y); }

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

        bool sentenceStart = true;   // следующее слово начинает предложение
        string prevWordLang;         // язык предыдущего слова (null — неизвестно)
        string lastLangBefore;       // язык слова перед последним
        bool lastManual;             // последнее слово уже меняли клавишей

        /// <summary>Предыдущее слово, после которого сразу начато текущее (для исправления задним числом).</summary>
        class PrevWord { public List<Stroke> Keys; public Layout Shown; public string Trail, LangBefore; public bool CapsShort, SentenceStart; }
        bool lastCapsShort, lastCapsStart;  // короткое слово с Caps Lock, исправление отложено
        PrevWord prevSnap;
        string lastCaseOrig;         // слово до исправления регистра — для отмены клавишей

        /// <summary>Зажата ли (кроме vk) какая-то клавиша дольше ms.</summary>
        bool HeldLong(int vk, int now, int ms)
        {
            foreach (var d in downAt.ToList())
            {
                if (d.Key == vk || now - d.Value <= ms) continue;
                // отпускание могло потеряться (Ctrl+Alt+Del, окно UAC) — сверяемся с системой
                if (Native.Sent == null && !Native.IsDown(d.Key)) { downAt.Remove(d.Key); continue; }
                return true;
            }
            return false;
        }

        void Spoil() { ResetAll(); spoiled = true; }

        void MouseMove(int x, int y)
        {
            if (cur.Count == 0 || !Strict) { mouseX = x; mouseY = y; return; }
            if (Math.Abs(x - mouseX) + Math.Abs(y - mouseY) < 2) return;
            mouseX = x; mouseY = y;
            if (++mouseMoves > MouseMovesMax) Spoil();   // в игре мышь двигается, пока жмут клавиши
        }

        void ResetAll() { cur.Clear(); lastValid = false; lastAuto = false; lastCaseOrig = null; sentenceStart = true; prevWordLang = null; prevSnap = null; }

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
                { ResetAll(); spoiled = false; shiftTaps = 0; }
                else if (m == Native.WM_MOUSEMOVE && cur.Count > 0)
                {
                    var ms = (Native.MSLLHOOKSTRUCT)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    MouseMove(ms.pt.X, ms.pt.Y);
                }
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
            int t0;
            if (downAt.TryGetValue(vk, out t0))
            {
                downAt.Remove(vk);
                // букву держали долго — это движение в игре, а не набор
                if (Clock() - t0 > HoldMs && cur.Any(k => k.Vk == vk)) Spoil();
            }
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

            int now = Clock();
            bool repeat = false;
            if (!IsModifier(vk))
            {
                int t0;
                if (downAt.TryGetValue(vk, out t0)) repeat = true;      // автоповтор: клавишу держат
                else
                {
                    if (downAt.Count > 20) downAt.Clear();            // потерянные отпускания
                    downAt[vk] = now;
                }
            }

            IntPtr hwnd = Native.Foreground();
            if (hwnd != lastHwnd) { ResetAll(); spoiled = false; lastHwnd = hwnd; excluded = IsExcluded(hwnd); fullscreen = Native.IsFullscreen(hwnd); }
            if (Paused || excluded) return false;
            if (fullscreen && S.GameOff) { ResetAll(); return false; }

            if (!IsModifier(vk) && MatchHotkey(vk)) return true;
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

            Layout L = TestCurrent ?? Find(Native.CurrentLayout());
            if (vk == VK_SPACE || vk == VK_RETURN || vk == VK_TAB)
            {
                if (repeat) { ResetAll(); spoiled = true; return false; }
                // буква ещё зажата, когда нажали пробел (W + прыжок) — это игра
                if (cur.Count > 0 && HeldLong(vk, now, HeldAtEndMs)) Spoil();
                if (spoiled) { ResetAll(); spoiled = false; return false; }
                bool sup = false;
                if (cur.Count > 0) sup = FinishWord(vk, L);
                else if (lastValid && vk == VK_SPACE) { lastTrail += " "; if (lastTrail.Length > 3) ResetAll(); }
                if (vk != VK_SPACE) lastValid = false;
                if (vk == VK_RETURN) sentenceStart = true;
                return sup;
            }
            if (L == null) { ResetAll(); return false; }
            if (repeat) { Spoil(); return false; }
            if (spoiled) return false;
            // аккорд: другая клавиша зажата уже давно (W + D)
            if (HeldLong(vk, now, ChordMs)) { Spoil(); return false; }
            if (Strict && cur.Count > 0 && now - lastKeyAt > GapMs) { Spoil(); return false; }
            lastKeyAt = now;

            var st = new Stroke(vk, ShiftHeld || Native.IsDown(VK_SHIFT), capsOn);
            if (L.Char(st) == '\0') { ResetAll(); return false; }
            if (cur.Count == 0)
            {
                BeginWord();
                mouseMoves = 0;
                if (Native.Sent == null) fullscreen = Native.IsFullscreen(hwnd);   // окно могли развернуть на весь экран
                capsOn = Native.CapsOn();   // сверяемся с системой в начале каждого слова
                st.Caps = capsOn;
                if (L.Char(st) == '\0') { ResetAll(); return false; }
            }
            cur.Add(st);
            if (cur.Count > 40) ResetAll();
            return false;
        }

        // ---------------------------------------------------------------- исправление
        bool FinishWord(int vk, Layout L)
        {
            var keys = cur; cur = new List<Stroke>();
            lastKeys = keys; lastShown = L; lastOrig = L; lastAuto = false; lastManual = false; lastCapsShort = false;
            lastTrail = vk == VK_SPACE ? " " : ""; lastValid = L != null;
            var prev = prevSnap; prevSnap = null;
            if (L == null) return false;

            Layout target = null;
            var enabled = Enabled;
            // в игре одиночная клавиша с пробелом — почти всегда управление, а не слово «я»
            bool gameLetter = Strict && keys.Count == 1;
            if (S.AutoSwitch && Lexicon.Loaded && !gameLetter && enabled.Any(x => x.Lang == L.Lang))
                target = Detector.Decide(keys, L, enabled, preferCyr, S.CyrToCyr, S.Never, prevWordLang);
            if (target == null && L.Lang != "en") preferCyr = L.Lang;

            Layout shown = target ?? L;
            string oldText = L.Render(keys), newText = shown.Render(keys);
            bool startOfSentence = sentenceStart;
            string core = Detector.Core(newText);
            sentenceStart = vk == VK_RETURN || (core.Length < newText.Length && ".!?…".IndexOf(newText[newText.Length - 1]) >= 0);

            string cased = CaseFix.Word(newText, shown.Lang, S.FixTwoCaps, S.FixCapsLock);
            bool capsAccident = cased != null && keys.Count > 0 && keys[0].Caps && S.FixCapsLock
                                && char.IsLower(core.FirstOrDefault());
            string capsPrevNew = null;
            if (cased == null && S.FixAllCaps && TypedWithCapsLock(keys, shown))
            {
                // Короткое слово капсом может быть аббревиатурой (США, ШІ): исправляем его,
                // только если следом тоже пошёл текст с Caps Lock — тогда и его задним числом.
                bool run = prev != null && prev.CapsShort;
                if (!Detector.IsAbbreviation(core) || run)
                {
                    cased = CaseFix.CapsWord(newText, startOfSentence);
                    capsAccident = cased != null;
                    if (run && cased != null) capsPrevNew = CaseFix.CapsWord(prev.Shown.Render(prev.Keys), prev.SentenceStart);
                }
                else { lastCapsShort = true; lastCapsStart = startOfSentence; }
            }
            string beforeCase = newText;
            lastLangBefore = prevWordLang;
            foreach (char ch in core) if (char.IsLetter(ch)) { prevWordLang = shown.Lang; break; }
            if (cased != null) { newText = cased; SetCase(keys, shown, newText); }

            // Исправление задним числом: «of вы» → «ща вы». Короткое слово вроде «of» само
            // по себе — нормальное английское, но если следом пошёл русский текст, его набрали не в той раскладке.
            string prevNew = capsPrevNew ?? RetroFix(prev, shown, core, target != null);
            if (prevNew != null && !Native.FocusIsPassword())
            {
                string prevOld = prev.Shown.Render(prev.Keys);
                Replace(prevOld.Length + prev.Trail.Length + oldText.Length, prevNew + prev.Trail + newText, vk);
                if (capsAccident && capsOn) TurnOffCaps();
                if (target != null) SwitchTo(target);
                lastCaseOrig = null; lastShown = shown; lastAuto = false; lastManual = true;
                if (vk != VK_SPACE) lastValid = false;
                if (shown.Lang != "en") preferCyr = shown.Lang;
                Report(prevOld + prev.Trail + oldText, prevNew + prev.Trail + newText, shown, true);
                return true;
            }
            if (target == null && cased == null) return false;
            if (Native.FocusIsPassword()) return false;

            Replace(oldText.Length, newText, vk);
            if (capsAccident && capsOn) TurnOffCaps();
            lastCaseOrig = cased != null ? beforeCase : null;
            if (target != null) SwitchTo(target);
            lastShown = shown; lastAuto = target != null;
            if (vk != VK_SPACE) lastValid = false;
            if (target != null && target.Lang != "en") preferCyr = target.Lang;
            Report(oldText, newText, shown, true);
            return true;
        }

        /// <summary>Начало нового слова: запоминаем предыдущее, если между ними только пробелы.</summary>
        void BeginWord()
        {
            prevSnap = lastValid && lastKeys != null && lastShown != null && !lastAuto && !lastManual && lastCaseOrig == null
                       && lastTrail.Length > 0 && lastTrail.Trim().Length == 0
                ? new PrevWord { Keys = lastKeys, Shown = lastShown, Trail = lastTrail, LangBefore = lastLangBefore,
                                 CapsShort = lastCapsShort, SentenceStart = lastCapsStart } : null;
            lastValid = false; lastAuto = false; lastCaseOrig = null;
        }

        /// <summary>Новый текст предыдущего слова, если его надо исправить задним числом, иначе null.</summary>
        string RetroFix(PrevWord p, Layout shown, string core, bool corrected)
        {
            if (p == null || !S.AutoSwitch || !Lexicon.Loaded) return null;
            if (p.Shown.Lang == shown.Lang || p.LangBefore == p.Shown.Lang) return null;  // до него был текст на том же языке
            if (p.Shown.Lang != "en" && shown.Lang != "en" && !S.CyrToCyr) return null;
            if (!S.LangOn(p.Shown.Lang)) return null;
            // текущее слово точно на новом языке
            if (!Detector.WordLike(core)) return null;
            if (!corrected && Lexicon.Zipf(core, shown.Lang) == 0) return null;
            if (!corrected && Lexicon.Zipf(core, p.Shown.Lang) > 0) return null;
            string oldW = Detector.Core(p.Shown.Render(p.Keys));
            string full = shown.Render(p.Keys), neu = Detector.Core(full);
            if (neu.Length == 0 || !Detector.WordLike(neu) || Lexicon.Norm(neu) == Lexicon.Norm(oldW)) return null;
            if (Detector.IsAbbreviation(oldW)) return null;
            if (S.Never.Contains(Lexicon.Norm(oldW)) || S.Never.Contains(Lexicon.Norm(neu))) return null;
            foreach (char c in full) if (char.IsDigit(c)) return null;
            bool word = neu.Length == 1
                ? Detector.OneLetter(shown.Lang).IndexOf(char.ToLowerInvariant(neu[0])) >= 0
                : Lexicon.Zipf(neu, shown.Lang) >= 3.0;
            return word ? full : null;
        }

        /// <summary>Все буквы слова набраны при включённом Caps Lock и без Shift.</summary>
        static bool TypedWithCapsLock(List<Stroke> keys, Layout l)
        {
            int letters = 0;
            foreach (var k in keys)
            {
                if (!char.IsLetter(l.Char(k))) continue;
                if (!k.Caps || k.Shift) return false;
                letters++;
            }
            return letters >= 2;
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

        bool MatchHotkey(int vk)
        {
            bool ctrl = Native.IsDown(VK_CONTROL), alt = Native.IsDown(VK_MENU);
            bool shift = ShiftHeld || Native.IsDown(VK_SHIFT), win = Native.IsDown(VK_LWIN) || Native.IsDown(VK_RWIN);
            Func<Hotkey, bool> hit = h => !h.IsEmpty && h.Vk == vk && h.Ctrl == ctrl && h.Alt == alt && h.Shift == shift && h.Win == win;
            if (hit(hkLast)) { ReleaseModifiers(); ConvertLast(); return true; }
            if (hit(hkSel)) { ReleaseModifiers(); ui.BeginInvoke(new Action(ConvertSelection)); return true; }
            if (hit(hkCase)) { ReleaseModifiers(); ui.BeginInvoke(new Action(ChangeCaseSelection)); return true; }
            if (hit(hkAuto))
            {
                ReleaseModifiers();
                S.AutoSwitch = !S.AutoSwitch;
                ResetAll();
                bool on = S.AutoSwitch;
                ui.BeginInvoke(new Action(() => { S.Save(); if (Notice != null) Notice("Автоисправление", on); }));
                return true;
            }
            return false;
        }

        /// <summary>
        /// Отпускает зажатые Ctrl/Alt/Shift/Win, чтобы наш ввод (Backspace, Ctrl+C, текст) не
        /// смешался с ними, и гасит «одиночный Alt/Win», чтобы не открылось меню или «Пуск».
        /// </summary>
        void ReleaseModifiers()
        {
            var inp = new List<Native.INPUT>();
            bool altOrWin = Native.IsDown(VK_MENU) || Native.IsDown(VK_LWIN) || Native.IsDown(VK_RWIN);
            if (altOrWin) Native.AddTap(inp, 0xE8); // неназначенная клавиша
            foreach (int m in new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, VK_LWIN, VK_RWIN })
                if (Native.IsDown(m)) Native.AddVk(inp, m, true);
            Native.Send(inp);
            lShift = rShift = false;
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
            if (Native.Sent != null) { SwitchedTo = l; return; }
            IntPtr hwnd = Native.GetForegroundWindow();
            Native.PostMessage(hwnd, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, l.Hkl);
        }

        void Report(string from, string to, Layout target, bool auto)
        {
            if (auto) S.Fixed++;
            var e = new JournalEntry { Time = DateTime.Now, From = from, To = to, Lang = target != null ? target.Code : "Aa", Auto = auto };
            Journal.Insert(0, e);
            if (Journal.Count > 100) Journal.RemoveAt(Journal.Count - 1);
            if (ui != null) ui.BeginInvoke(new Action(() => { if (Converted != null) Converted(e); }));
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

            if (lastCaseOrig != null)
            {   // отмена исправления регистра: вернуть слово как было набрано
                string now = lastShown.Render(lastKeys), orig = lastCaseOrig;
                lastCaseOrig = null; lastAuto = false; lastManual = true;
                SetCase(lastKeys, lastShown, orig);
                Replace(now.Length + lastTrail.Length, orig + lastTrail, 0);
                Report(now, orig, lastShown, false);
                return;
            }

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
            lastManual = true;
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
            lastManual = true;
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
