// Тесты распознавания раскладки. Запуск: см. README («Сборка»).
using System; using System.Collections.Generic; using System.Linq; using KeyFlip;
static class T {
  static Layout EN = new Layout("en", "`1234567890-=qwertyuiop[]\\asdfghjkl;'zxcvbnm,./", "~!@#$%^&*()_+QWERTYUIOP{}|ASDFGHJKL:\"ZXCVBNM<>?");
  static Layout RU = new Layout("ru", "ё1234567890-=йцукенгшщзхъ\\фывапролджэячсмитьбю.", "Ё!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЪ/ФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,");
  static Layout UK = new Layout("uk", "'1234567890-=йцукенгшщзхїґфівапролджєячсмитьбю.", "₴!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЇҐФІВАПРОЛДЖЄЯЧСМИТЬБЮ,");
  static List<Stroke> Keys(string s, Layout l) { var r=new List<Stroke>(); foreach(char c in s){ Stroke k; if(!l.Find(c,out k)) throw new Exception("no "+c); r.Add(k);} return r; }
  static int fails=0;
  static void CW(string w,bool start,string expect){ var r=CaseFix.CapsWord(w,start); bool ok=r==expect; if(!ok) fails++; Console.WriteLine((ok?"ok   ":"FAIL ")+"caps "+w+" -> "+(r??"(нет)")); }
  static void HK(string src,string str,string disp,string prob){ var h=Hotkey.Parse(src); bool ok=h.ToString()==str && h.Display==disp && h.Problem()==prob; if(!ok) fails++; Console.WriteLine((ok?"ok   ":"FAIL ")+"hotkey '"+src+"' -> '"+h+"' / "+h.Display+" / "+h.Problem()); }
  static void CF(string w,bool two,bool caps,string expect){ var r=CaseFix.Word(w,"ru",two,caps); bool ok=r==expect; if(!ok) fails++; Console.WriteLine((ok?"ok   ":"FAIL ")+"case "+w+" -> "+(r??"(нет)")); }
  static void TG(string w,string expect){ var r=CaseFix.Toggle(w); bool ok=r==expect; if(!ok) fails++; Console.WriteLine((ok?"ok   ":"FAIL ")+"toggle "+w+" -> "+r); }
  static void Check(string typed, Layout cur, string expect, Layout[] langs, bool cyr=false) {
    var k=Keys(typed,cur); var d=Detector.Decide(k,cur,langs,"ru",cyr,new HashSet<string>());
    string got = d==null? typed : d.Render(k);
    bool ok= got==expect; if(!ok) fails++;
    Console.WriteLine((ok?"ok   ":"FAIL ")+typed+" ["+cur.Lang+"] -> "+got+(ok?"":"   (expected "+expect+")"));
  }
  static void Main(){
    Console.OutputEncoding=System.Text.Encoding.UTF8; var t=DateTime.Now; Lexicon.Load(); Console.WriteLine("load ms "+(DateTime.Now-t).TotalMilliseconds+" "+Lexicon.Loaded);
    foreach(var l in new[]{EN,RU,UK}) { bool ok=l.Detected==l.Lang; if(!ok) fails++; Console.WriteLine((ok?"ok   ":"FAIL ")+"detect "+l.Lang+" -> "+l.Detected); }
    var all=new[]{EN,RU,UK}; var enru=new[]{EN,RU}; var enuk=new[]{EN,UK};
    Check("ghbdtn",EN,"привет",enru); Check("ghbdtn",EN,"привет",all);
    Check("ghbdsn",EN,"привіт",enuk); Check("ghbdsn",EN,"привіт",all);
    Check("руддщ",RU,"hello",all); Check("руддщ",UK,"hello",all);
    Check("Ghbdtn?",EN,"Привет,",enru); Check(",eltn",EN,"будет",enru); Check("[jhjij",EN,"хорошо",enru);
    Check("ghbdtn/",EN,"привет.",enru);
    Check("hello",EN,"hello",all); Check("привет",RU,"привет",all); Check("привіт",UK,"привіт",all);
    Check("nj",EN,"то",enru); Check("yt",EN,"не",enru); Check("ok",EN,"ok",all); Check("a",EN,"a",all);
    Check("ЗКШМУЕ",RU,"PRIVET",enru);
    Check("test123",EN,"test123",all); Check("email@x",EN,"email@x",all);
    Check("ЯКЩО",RU,"ЯКЩО",all);

    Check("ljdsdfybt",EN,"довывание",enru);
    Check("cnfkb",EN,"стали",enru); Check("ntrcn",EN,"текст",enru);
    Check("цщкдв",RU,"world",all);
    Check("привыт",RU,"привіт",all,true); Check("привыт",RU,"привыт",all,false);
    Check("ntcn",EN,"тест",enru); Check("ltkf",EN,"дела",enru);
    Check("plfhjdf",EN,"здарова",enru);
    Check("dbgecnbnb",EN,"випустити",enuk);
    Check("lzre.",EN,"дякую",enuk);
    Check("vjz",EN,"моя",enru);
    Check("Ntrcn",EN,"Текст",enru);
    Check("z",EN,"я",enru); Check("Z",EN,"Я",enru); Check("d",EN,"в",enru); Check("b",EN,"и",enru); Check("c?",EN,"с,",enru);
    Check("s",EN,"і",enuk); Check("s",EN,"s",enru); Check("a",EN,"a",enru); Check("i",EN,"i",enru); Check("x",EN,"x",enru);
    Check("ф",RU,"a",enru); Check("ш",RU,"i",enru); Check("я",RU,"я",enru); Check("в",UK,"в",enuk); Check("ы",RU,"ы",enru);
    Check("z",EN,"я",all);
    Check("ШІ",UK,"ШІ",all); Check("ЫШ",RU,"ЫШ",all); Check("США",RU,"США",all); Check("ЗСУ",UK,"ЗСУ",all); Check("GHBDTN",EN,"ПРИВЕТ",enru); Check("Ші",UK,"Is",all);
    CF("ПРивет",true,false,"Привет"); CF("ПРивет,",true,false,"Привет,"); CF("ПРограммирование",true,false,"Программирование");
    CF("HEllo",true,false,"Hello"); CF("США",true,false,null); CF("IPhone",true,false,"Iphone"); CF("ПРи",true,false,"При"); CF("ГРр",true,false,null); CF("Привет",true,false,null);
    CF("пРИВЕТ",false,true,"Привет"); CF("пРИВЕТ!",false,true,"Привет!"); CF("iPHONE",false,true,"Iphone"); CF("ПРИВЕТ",true,true,null); CF("ПРивет",false,false,null);
    TG("ПРИВЕТ, КАК ДЕЛА? ВСЁ ХОРОШО.","Привет, как дела? Всё хорошо."); TG("HELLO, I AM HERE","Hello, I am here"); TG("Привет","ПРИВЕТ"); TG("123","123");
    CW("ПРИВЕТ",true,"Привет"); CW("ПРИВЕТ",false,"привет"); CW("ДЕЛА?",false,"дела?"); CW("«ДОМ»,",false,"«дом»,"); CW("Я",true,null); CW("A1",false,null); CW("Привет",false,null); CW("П'ЯТЬ",false,"п'ять");
    HK("Pause","Pause","Pause",""); HK("Shift+Pause","Shift+Pause","Shift + Pause",""); HK("ctrl+alt+K","Ctrl+Alt+K","Ctrl + Alt + K","");
    HK("Ctrl+Shift+Space","Ctrl+Shift+Space","Ctrl + Shift + Пробел",""); HK("Win+Oemtilde","Win+Oemtilde","Win + `","");
    HK("Shift+A","Shift+A","Shift + A","С этой клавишей нужен Ctrl, Alt или Win"); HK("Q","Q","Q","С этой клавишей нужен Ctrl, Alt или Win");
    HK("F9","F9","F9",""); HK("","","не задано",""); HK("Ctrl+","","не задано","");
    Console.WriteLine("fails "+fails);
    Environment.Exit(fails==0?0:1);
  }
}
