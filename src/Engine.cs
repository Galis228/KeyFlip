// KeyFlip — раскладки клавиатуры и распознавание языка.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace KeyFlip
{
    struct Stroke
    {
        public byte Vk;
        public bool Shift, Caps;
        public Stroke(int vk, bool shift, bool caps) { Vk = (byte)vk; Shift = shift; Caps = caps; }
    }

    class Layout
    {
        public IntPtr Hkl;
        public string Lang;           // en / ru / uk
        readonly char[] map = new char[512];

        public string Code { get { return Lang == "uk" ? "UA" : Lang.ToUpperInvariant(); } }
        public string Title
        {
            get { return Lang == "en" ? "English" : Lang == "ru" ? "Русский" : "Українська"; }
        }

        /// <summary>Раскладка из строк символов (порядок клавиш — как в KeyOrder). Для тестов.</summary>
        public const string KeyOrder = "\u00C0\u0031\u0032\u0033\u0034\u0035\u0036\u0037\u0038\u0039\u0030\u00BD\u00BBQWERTYUIOP\u00DB\u00DD\u00DCASDFGHJKL\u00BA\u00DEZXCVBNM\u00BC\u00BE\u00BF";
        public Layout(string lang, string lower, string upper)
        {
            Lang = lang; Hkl = new IntPtr(lang.GetHashCode());
            for (int i = 0; i < KeyOrder.Length; i++)
            {
                map[KeyOrder[i] * 2] = lower[i];
                map[KeyOrder[i] * 2 + 1] = upper[i];
            }
            map[0x20 * 2] = ' '; map[0x20 * 2 + 1] = ' ';
        }

        public static string LangOf(IntPtr hkl)
        {
            int id = (int)((long)hkl & 0x3FF);
            if (id == 0x09) return "en";
            if (id == 0x19) return "ru";
            if (id == 0x22) return "uk";
            return null;
        }

        public Layout(IntPtr hkl)
        {
            Hkl = hkl;
            var state = new byte[256];
            var sb = new StringBuilder(8);
            for (int vk = 0x20; vk < 0xE0; vk++)
            {
                if (vk >= 0x60 && vk <= 0x6F) continue; // цифровой блок — не трогаем
                for (int sh = 0; sh < 2; sh++)
                {
                    Array.Clear(state, 0, 256);
                    if (sh == 1) { state[0x10] = 0x80; state[0xA0] = 0x80; }
                    uint scan = Native.MapVirtualKeyEx((uint)vk, 0, hkl);
                    sb.Length = 0;
                    int r = Native.ToUnicodeEx((uint)vk, scan, state, sb, 8, 4, hkl);
                    if (r < 0)
                    {   // мёртвая клавиша — сбрасываем её состояние
                        Array.Clear(state, 0, 256); sb.Length = 0;
                        Native.ToUnicodeEx(0x20, Native.MapVirtualKeyEx(0x20, 0, hkl), state, sb, 8, 4, hkl);
                        continue;
                    }
                    if (r >= 1 && sb.Length > 0 && sb[0] >= 0x20 && sb[0] != 0x7F) map[vk * 2 + sh] = sb[0];
                }
            }
            Lang = DetectLang() ?? LangOf(hkl);
        }

        /// <summary>Язык по буквам, которые раскладка реально печатает (а не по коду языка Windows).</summary>
        public string Detected { get { return DetectLang(); } }

        string DetectLang()
        {
            char q = map['Q' * 2], w = map['W' * 2], y = map['Y' * 2], z = map['Z' * 2], s = map['S' * 2];
            if (q == 'q' && w == 'w' && y == 'y' && z == 'z') return "en";
            if (q != 'й' || w != 'ц') return null;
            for (int i = 0; i < map.Length; i++) if (map[i] == 'ў') return null; // белорусская
            if (s == 'і') return "uk";
            if (s == 'ы') return "ru";
            return null;
        }

        public string HklText { get { return ((long)Hkl & 0xFFFFFFFFL).ToString("X8"); } }

        public char Char(Stroke s)
        {
            char c = map[s.Vk * 2 + (s.Shift ? 1 : 0)];
            if (s.Caps && char.IsLetter(c)) c = char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c);
            return c;
        }

        public bool Produces(int vk) { return map[vk * 2] != '\0' || map[vk * 2 + 1] != '\0'; }

        public string Render(IList<Stroke> keys)
        {
            var sb = new StringBuilder(keys.Count);
            foreach (var k in keys) { char c = Char(k); if (c != '\0') sb.Append(c); }
            return sb.ToString();
        }

        /// <summary>Находит клавишу, которая в этой раскладке даёт символ c.</summary>
        public bool Find(char c, out Stroke s)
        {
            for (int i = 0; i < map.Length; i++)
                if (map[i] == c) { s = new Stroke(i / 2, (i & 1) == 1, false); return true; }
            s = new Stroke(); return false;
        }

        /// <summary>Все раскладки клавиатуры Windows; Lang == null — язык не поддерживается.</summary>
        public static List<Layout> Installed()
        {
            var res = new List<Layout>();
            var arr = new IntPtr[64];
            int n = Native.GetKeyboardLayoutList(64, arr);
            for (int i = 0; i < n; i++)
            {
                try { res.Add(new Layout(arr[i])); } catch { }
            }
            return res;
        }
    }

    /// <summary>Частотные словари (Zipf) и триграммные модели en/ru/uk.</summary>
    static class Lexicon
    {
        static readonly Dictionary<string, Dictionary<string, byte>> words = new Dictionary<string, Dictionary<string, byte>>();
        static readonly Dictionary<string, Dictionary<string, short>> tri = new Dictionary<string, Dictionary<string, short>>();
        public static bool Loaded;

        public static void Load()
        {
            var asm = typeof(Lexicon).Assembly;
            using (var s = asm.GetManifestResourceStream("dict.dat"))
            {
                if (s == null) return;
                using (var gz = new GZipStream(s, CompressionMode.Decompress))
                using (var rd = new StreamReader(gz, Encoding.UTF8))
                {
                    Dictionary<string, byte> w = null; Dictionary<string, short> t = null;
                    string line;
                    while ((line = rd.ReadLine()) != null)
                    {
                        if (line.StartsWith("#w "))
                        { w = new Dictionary<string, byte>(); t = null; words[line.Substring(3)] = w; continue; }
                        if (line.StartsWith("#t "))
                        { t = new Dictionary<string, short>(); w = null; tri[line.Substring(3)] = t; continue; }
                        int tab = line.IndexOf('\t');
                        if (tab <= 0) continue;
                        string k = line.Substring(0, tab);
                        int v = int.Parse(line.Substring(tab + 1));
                        if (w != null) { if (!w.ContainsKey(k)) w[k] = (byte)v; }
                        else if (t != null) t[k] = (short)v;
                    }
                }
            }
            Loaded = true;
        }

        public static double Zipf(string word, string lang)
        {
            Dictionary<string, byte> d;
            if (word.Length == 0 || !words.TryGetValue(lang, out d)) return 0;
            byte z;
            return d.TryGetValue(Norm(word), out z) ? z / 10.0 : 0;
        }

        public static double Tri(string word, string lang)
        {
            Dictionary<string, short> d;
            if (!tri.TryGetValue(lang, out d)) return -20;
            string s = "^" + Norm(word) + "$";
            int n = s.Length - 2; double sum = 0;
            for (int i = 0; i < n; i++)
            {
                short v;
                sum += d.TryGetValue(s.Substring(i, 3), out v) ? v / 10.0 : -17.0;
            }
            return sum / n;
        }

        public static string Norm(string w) { return w.ToLowerInvariant().Replace('’', '\'').Replace('ʼ', '\''); }
    }

    /// <summary>Решает, набрано ли слово не в той раскладке.</summary>
    static class Detector
    {
        const string Trail = ".,!?;:)]}»\"'…";
        const string Lead = "([{«\"'";

        public static string Core(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && Lead.IndexOf(s[a]) >= 0) a++;
            while (b > a && Trail.IndexOf(s[b - 1]) >= 0) b--;
            return s.Substring(a, b - a);
        }

        public static bool WordLike(string t)
        {
            if (t.Length == 0) return false;
            foreach (char c in t) if (!char.IsLetter(c) && c != '\'' && c != '-' && c != '’') return false;
            return char.IsLetter(t[0]);
        }

        static double MinZipf(int len) { return len <= 1 ? 99 : len == 2 ? 4.2 : len == 3 ? 3.3 : 0; }

        /// <summary>Возвращает раскладку, в которой слово надо было набрать, или null.</summary>
        public static Layout Decide(IList<Stroke> keys, Layout cur, IList<Layout> langs, string preferCyr, bool cyrToCyr, ICollection<string> never)
        {
            return Decide(keys, cur, langs, preferCyr, cyrToCyr, never, null);
        }

        // Однобуквенные слова каждого языка
        /// <summary>Короткое слово целиком заглавными (2–4 буквы) — скорее всего аббревиатура.</summary>
        public static bool IsAbbreviation(string core)
        {
            int letters = 0;
            foreach (char c in core) { if (char.IsLower(c)) return false; if (char.IsLetter(c)) letters++; }
            return letters >= 2 && letters <= 4;
        }

        public static string OneLetter(string lang)
        {
            return lang == "en" ? "ai" : lang == "ru" ? "вискуоая" : lang == "uk" ? "віузаояй" : "";
        }

        /// <summary>
        /// prevLang — язык предыдущего слова в этом же месте (null — неизвестно). Нужен для
        /// слов из одной буквы: «z» → «я», но «plan b» остаётся как есть.
        /// </summary>
        public static Layout Decide(IList<Stroke> keys, Layout cur, IList<Layout> langs, string preferCyr, bool cyrToCyr, ICollection<string> never, string prevLang)
        {
            string full = cur.Render(keys);
            if (full.Length < 1) return null;
            foreach (char c in full) if (char.IsDigit(c) || c == '@' || c == '_' || c == '#') return null;
            if (full.Contains("://") || full.StartsWith("www")) return null;
            string src = Core(full);
            if (never.Contains(Lexicon.Norm(src))) return null;
            if (src.Length == 1) return DecideOne(keys, cur, langs, preferCyr, never, prevLang, src[0]);
            if (IsAbbreviation(src)) return null;   // ШІ, США, ЗСУ — не трогаем
            if (full.Length < 2) return null;
            double zs = WordLike(src) ? Lexicon.Zipf(src, cur.Lang) : 0;
            if (src.Length == 1 && "aiAI".IndexOf(src[0]) < 0) zs = 0;

            Layout best = null; double bestScore = double.MinValue;
            foreach (var l in langs)
            {
                if (l == cur || l.Lang == cur.Lang) continue;
                bool cyr = cur.Lang != "en" && l.Lang != "en";
                if (cyr && !cyrToCyr) continue;
                string t = Core(l.Render(keys));
                if (t.Length < 2 || !WordLike(t) || Lexicon.Norm(t) == Lexicon.Norm(src)) continue;
                if (never.Contains(Lexicon.Norm(t))) continue;
                double zt = Lexicon.Zipf(t, l.Lang);
                double bonus = l.Lang == preferCyr ? 0.7 : 0;
                double need = cyr ? 2.5 : 1.5;
                if (zt > 0 && zt >= MinZipf(t.Length) && zt - zs >= need && (!cyr || zs == 0))
                {
                    if (zt + bonus > bestScore) { bestScore = zt + bonus; best = l; }
                    continue;
                }
                if (cyr || zs > 0 || t.Length < 4) continue;
                double ss = src.Length >= 2 ? Lexicon.Tri(src, cur.Lang) : -20;
                double st = Lexicon.Tri(t, l.Lang);
                if (ss < -9.5 && st - ss > 3.0)
                {
                    double sc = st - ss - 10 + bonus * 0.3;
                    if (sc > bestScore) { bestScore = sc; best = l; }
                }
            }
            return best;
        }

        static Layout DecideOne(IList<Stroke> keys, Layout cur, IList<Layout> langs, string preferCyr, ICollection<string> never, string prevLang, char ch)
        {
            if (!char.IsLetter(ch)) return null;
            if (OneLetter(cur.Lang).IndexOf(char.ToLowerInvariant(ch)) >= 0) return null; // это и так слово
            if (prevLang == cur.Lang) return null;   // рядом слова на этом же языке: «plan b»
            Layout best = null;
            foreach (var l in langs)
            {
                if (l.Lang == cur.Lang || (cur.Lang != "en" && l.Lang != "en")) continue;
                string t = Core(l.Render(keys));
                if (t.Length != 1 || never.Contains(Lexicon.Norm(t))) continue;
                if (OneLetter(l.Lang).IndexOf(char.ToLowerInvariant(t[0])) < 0) continue;
                if (best == null || l.Lang == prevLang || (best.Lang != prevLang && l.Lang == preferCyr)) best = l;
            }
            return best;
        }

        /// <summary>Оценка того, насколько текст похож на язык (для выделенного текста).</summary>
        public static double TextScore(string text, string lang)
        {
            double s = 0; int n = 0;
            foreach (var raw in text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string w = Core(raw);
                if (w.Length == 0) continue;
                double z = Lexicon.Zipf(w, lang);
                s += z > 0 ? 3 + z : (w.Length >= 2 && WordLike(w) ? Math.Max(-6, Lexicon.Tri(w, lang) + 6) : -3);
                n++;
            }
            return n == 0 ? -99 : s / n;
        }
    }
}

namespace KeyFlip
{
    /// <summary>Исправление регистра: «ПРивет», «пРИВЕТ» (случайный Caps Lock), ВЕСЬ ТЕКСТ КАПСОМ.</summary>
    static class CaseFix
    {
        static bool Letters(string s, int from)
        {
            for (int i = from; i < s.Length; i++) if (!char.IsLetter(s[i]) && s[i] != '\'' && s[i] != '-') return false;
            return true;
        }

        /// <summary>Исправленное слово или null. capsLock — включён ли сейчас Caps Lock.</summary>
        public static string Word(string full, string lang, bool twoCaps, bool capsAccident)
        {
            string c = Detector.Core(full);
            if (c.Length < 3 || !Letters(c, 0)) return null;
            int at = full.IndexOf(c, StringComparison.Ordinal);
            string res = null;

            // ДВе ЗАглавные: две первые большие, остальные (минимум две) маленькие
            if (twoCaps && char.IsUpper(c[0]) && char.IsUpper(c[1]))
            {
                bool restLower = true; int lowers = 0;
                for (int i = 2; i < c.Length; i++)
                {
                    if (char.IsUpper(c[i])) { restLower = false; break; }
                    if (char.IsLower(c[i])) lowers++;
                }
                if (restLower && (lowers >= 2 || Lexicon.Zipf(c, lang) > 0))
                    res = c.Substring(0, 1) + c.Substring(1).ToLower();
            }

            // пРИВЕТ: первая маленькая, остальные большие — признак случайного Caps Lock
            if (capsAccident && char.IsLower(c[0]))
            {
                bool restUpper = true; int uppers = 0;
                for (int i = 1; i < c.Length; i++)
                {
                    if (char.IsLower(c[i])) { restUpper = false; break; }
                    if (char.IsUpper(c[i])) uppers++;
                }
                if (restUpper && uppers >= 2) res = char.ToUpper(c[0]) + c.Substring(1).ToLower();
            }
            return res == null ? null : full.Substring(0, at) + res + full.Substring(at + c.Length);
        }

        /// <summary>
        /// Слово, набранное с включённым Caps Lock («ПРИВЕТ»): строчными, а в начале
        /// предложения — с заглавной. null — не похоже на слово.
        /// </summary>
        public static string CapsWord(string full, bool sentenceStart)
        {
            string c = Detector.Core(full);
            if (c.Length < 2 || !Letters(c, 0) || !IsAllUpper(c)) return null;
            int at = full.IndexOf(c, StringComparison.Ordinal);
            string low = c.ToLower();
            if (sentenceStart) low = char.ToUpper(low[0]) + low.Substring(1);
            return full.Substring(0, at) + low + full.Substring(at + c.Length).ToLower();
        }

        public static bool IsAllUpper(string text)
        {
            bool any = false;
            foreach (char ch in text)
            {
                if (char.IsLower(ch)) return false;
                if (char.IsUpper(ch)) any = true;
            }
            return any;
        }

        /// <summary>ТЕКСТ КАПСОМ → «Текст как в предложении». Иначе — ВСЁ ЗАГЛАВНЫМИ.</summary>
        public static string Toggle(string text)
        {
            if (!IsAllUpper(text)) return text.ToUpper();
            var sb = new System.Text.StringBuilder(text.ToLower());
            bool start = true;
            for (int i = 0; i < sb.Length; i++)
            {
                char ch = sb[i];
                if (char.IsLetter(ch))
                {
                    if (start) sb[i] = char.ToUpper(ch);
                    start = false;
                }
                else if (ch == '.' || ch == '!' || ch == '?' || ch == '\n' || ch == '…') start = true;
            }
            // английское «I» как отдельное слово
            string s = sb.ToString();
            s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![\p{L}'])i(?=['\s.,!?;:]|$)", "I");
            return s;
        }
    }
}
