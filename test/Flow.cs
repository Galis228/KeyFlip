// Сквозные тесты обработки слова (без Windows: ввод перехватывается в Native.Sent).
using System; using System.Collections.Generic; using System.Text; using KeyFlip;
static class Flow {
  static int fails = 0;
  static Layout EN = new Layout("en", "`1234567890-=qwertyuiop[]\\asdfghjkl;'zxcvbnm,./", "~!@#$%^&*()_+QWERTYUIOP{}|ASDFGHJKL:\"ZXCVBNM<>?");
  static Layout RU = new Layout("ru", "ё1234567890-=йцукенгшщзхъ\\фывапролджэячсмитьбю.", "Ё!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЪ/ФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,");
  // текст -> нажатия; caps — включён ли Caps Lock (тогда буквы без Shift — заглавные)
  static List<Stroke> Keys(string text, Layout l, bool caps) {
    var r = new List<Stroke>();
    foreach (char c in text) {
      Stroke k; char want = c;
      if (caps && char.IsLetter(c)) want = char.IsUpper(c) ? char.ToLower(c) : char.ToUpper(c);
      if (!l.Find(want, out k)) throw new Exception("no key for " + c);
      k.Caps = caps; r.Add(k);
    }
    return r;
  }
  // Применяет записанный ввод к строке на экране
  static string Apply(string screen) {
    var sb = new StringBuilder(screen); bool caps = false;
    foreach (var i in Native.Sent) {
      var k = i.u.ki; bool up = (k.dwFlags & Native.KEYEVENTF_KEYUP) != 0;
      if (up) continue;
      if ((k.dwFlags & Native.KEYEVENTF_UNICODE) != 0) sb.Append((char)k.wScan);
      else if (k.wVk == 0x08) { if (sb.Length > 0) sb.Length--; }
      else if (k.wVk == 0x0D) sb.Append('\n');
      else if (k.wVk == 0x14) caps = true;
    }
    return sb.ToString() + (caps ? "  [CapsLock выкл]" : "");
  }
  static Layout UK_ = new Layout("uk", "'1234567890-=йцукенгшщзхїґфівапролджєячсмитьбю.", "₴!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЇҐФІВАПРОЛДЖЄЯЧСМИТЬБЮ,");
  static Switcher New(Settings s) { return new Switcher(s, new List<Layout> { EN, RU, UK_ }); }
  static void Case(string name, Switcher sw, string typed, Layout l, bool caps, string screenBefore, string expect) {
    Native.Sent = new List<Native.INPUT>(); Native.SimCaps = caps; sw.TestCapsOn = caps;
    var keys = Keys(typed, l, caps);
    string screen = screenBefore + l.Render(keys);
    bool sup = sw.TestWord(keys, l, 0x20);
    string got = sup ? Apply(screen) : screen + " ";
    bool ok = got == expect; if (!ok) fails++;
    Console.WriteLine((ok ? "ok   " : "FAIL ") + name + ": «" + got + "»" + (ok ? "" : "  ожидалось «" + expect + "»"));
  }
  static int clock = 100000;
  // Нажатия: "w+" — нажать, "w-" — отпустить, "w" — нажать и отпустить, "300" — пауза в мс, "_" — пробел, "m" — движение мыши
  static string Play(Switcher sw, string script) {
    Native.Sent = new List<Native.INPUT>(); string screen = "";
    foreach (var tok in script.Split(' ')) {
      int ms; if (int.TryParse(tok, out ms)) { clock += ms; continue; }
      if (tok == "m") { sw.TestMouseMove(clock % 1000, clock % 777); clock += 5; continue; }
      string key = tok.TrimEnd('+', '-'); int vk = key == "_" ? 0x20 : char.ToUpper(key[0]);
      bool down = !tok.EndsWith("-"), up = !tok.EndsWith("+");
      if (down) { int before = Native.Sent.Count; bool sup = sw.TestKey(vk, true);
        if (Native.Sent.Count > before || sup) { screen = Apply(screen); Native.Sent.Clear(); }
        if (!sup) screen += vk == 0x20 ? " " : key.ToLower(); }
      clock += 30;
      if (up) { sw.TestKey(vk, false); clock += 40; }
    }
    return screen;
  }
  static void G(string name, Switcher sw, bool full, string script, string expect) {
    sw.TestFullscreen = full; sw.TestCurrent = EN; Native.SimCaps = false; sw.TestCapsOn = false; string got = Play(sw, script);
    bool ok = got == expect; if (!ok) fails++;
    Console.WriteLine((ok ? "ok   " : "FAIL ") + name + ": «" + got + "»" + (ok ? "" : "  ожидалось «" + expect + "»"));
  }
  static void Games() {
    Switcher.Clock = () => clock; var s = new Settings();
    G("обычный набор", New(s), false, "g h b d t n _", "привет ");
    G("быстрый набор с перекрытием", New(s), false, "g+ h+ g- b+ h- d+ b- t+ d- n+ t- n- _", "привет ");
    G("набор в чате игры", New(s), true, "g h b d t n _", "привет ");
    G("зажатая W + пробел (прыжок)", New(s), true, "w+ 400 _ w-", "w ");
    G("W зажата с автоповтором", New(s), false, "w+ 500 w+ w+ _ w-", "www ");
    G("аккорд W+D", New(s), false, "w+ 300 d+ 50 _ w- d-", "wd ");
    G("долгое нажатие буквы", New(s), false, "z+ 500 z- _", "z ");
    G("одна буква в игре", New(s), true, "z _", "z ");
    G("одна буква не в игре", New(s), false, "z _", "я ");
    G("мышь во время слова в игре", New(s), true, "g h m m m m m m m m b d t n _", "ghbdtn ");
    G("долгие паузы в игре", New(s), true, "g 2000 h 2000 b d t n _", "ghbdtn ");
    G("после порченого — снова работает", New(s), true, "w+ 500 w+ _ w- g h b d t n _", "ww привет ");
  }
  static void Main() {
    Console.OutputEncoding = Encoding.UTF8; Lexicon.Load(); Native.Sent = new List<Native.INPUT>();
    var s = new Settings(); var sw = New(s);
    Case("раскладка", sw, "ghbdtn", EN, false, "", "привет ");
    Case("две заглавные", sw, "ПРивет", RU, false, "", "Привет ");
    Case("две заглавные + запятая", sw, "ПРивет,", RU, false, "", "Привет, ");
    Case("две заглавные, автопереключение выкл", New(new Settings { AutoSwitch = false }), "ПРивет", RU, false, "", "Привет ");
    Case("caps lock, начало", New(s), "ПРИВЕТ", RU, true, "", "Привет   [CapsLock выкл]");
    sw = New(s);
    Case("caps lock, короткое первое слово ждёт", sw, "КАК", RU, true, "", "КАК ");
    Case("caps lock, следом капс — оба исправлены", sw, "ДЕЛА?", RU, true, "КАК ", "Как дела?   [CapsLock выкл]");
    Case("caps lock, после ?", sw, "ХОРОШО", RU, true, "Как дела? ", "Как дела? Хорошо   [CapsLock выкл]");
    sw = New(s);
    Case("США с Caps Lock", sw, "США", RU, true, "", "США ");
    Case("дальше обычный текст — США остаётся", sw, "это", RU, false, "США ", "США это ");
    Case("ШІ через Shift не переводится в IS", New(s), "ШІ", UK_, false, "", "ШІ ");
    Case("пРИВЕТ", New(s), "пРИВЕТ", RU, true, "", "Привет   [CapsLock выкл]");
    Case("капс через Shift не трогаем", New(s), "ПРИВЕТ", RU, false, "", "ПРИВЕТ ");
    Case("caps lock + не та раскладка", New(s), "GHBDTN", EN, true, "", "Привет   [CapsLock выкл]");
    Case("caps lock выкл. в настройках", New(new Settings { FixAllCaps = false }), "ПРИВЕТ", RU, true, "", "ПРИВЕТ ");
    sw = New(s);
    Case("одна буква в начале", sw, "z", EN, false, "", "я ");
    Case("слово после неё", sw, "[jxe", EN, false, "я ", "я хочу ");
    sw = New(s);
    Case("английское слово", sw, "plan", EN, false, "", "plan ");
    Case("plan b не трогаем", sw, "b", EN, false, "plan ", "plan b ");
    sw = New(s);
    Case("русское слово", sw, "кот", RU, false, "", "кот ");
    Case("ghbdtn после русского", sw, "b", EN, false, "кот ", "кот и ");
    sw = New(s);
    Case("of — обычное английское", sw, "of", EN, false, "", "of ");
    Case("of вы → ща вы", sw, "ds", EN, false, "of ", "ща вы ");
    sw = New(s);
    Case("ye → ну (по словарю)", sw, "ye", EN, false, "", "ну ");
    sw = New(s);
    Case("of", sw, "of", EN, false, "", "of ");
    Case("of + «вы» набрано по-русски → ща вы", sw, "вы", RU, false, "of ", "ща вы ");
    sw = New(s);
    Case("the", sw, "the", EN, false, "", "the ");
    Case("list", sw, "list", EN, false, "the ", "the list ");
    Case("of", sw, "of", EN, false, "the list ", "the list of ");
    Case("of + русское не трогаем (до него английский)", sw, "dtotq", EN, false, "the list of ", "the list of вещей ");
    sw = New(s);
    Case("hello", sw, "hello", EN, false, "", "hello ");
    Case("hello мир — hello не трогаем", sw, "vbh", EN, false, "hello ", "hello мир ");
    // отмена клавишей
    sw = New(s);
    Case("caps lock для отмены", sw, "ПРИВЕТ", RU, true, "", "Привет   [CapsLock выкл]");
    Native.Sent = new List<Native.INPUT>(); sw.TestPause();
    string undo = Apply("Привет ");
    bool okU = undo == "ПРИВЕТ "; if (!okU) fails++;
    Console.WriteLine((okU ? "ok   " : "FAIL ") + "отмена: «" + undo + "»");
    // ---- игры: ввод по клавишам с часами
    Games();
    Console.WriteLine("flow fails " + fails);
    Environment.Exit(fails == 0 ? 0 : 1);
  }
}
