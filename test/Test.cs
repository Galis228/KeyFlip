// Тесты распознавания раскладки. Запуск: см. README («Сборка»).
using System; using System.Collections.Generic; using System.Linq; using KeyFlip;
static class T {
  static Layout EN = new Layout("en", "`1234567890-=qwertyuiop[]\\asdfghjkl;'zxcvbnm,./", "~!@#$%^&*()_+QWERTYUIOP{}|ASDFGHJKL:\"ZXCVBNM<>?");
  static Layout RU = new Layout("ru", "ё1234567890-=йцукенгшщзхъ\\фывапролджэячсмитьбю.", "Ё!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЪ/ФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,");
  static Layout UK = new Layout("uk", "'1234567890-=йцукенгшщзхїґфівапролджєячсмитьбю.", "₴!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЇҐФІВАПРОЛДЖЄЯЧСМИТЬБЮ,");
  static List<Stroke> Keys(string s, Layout l) { var r=new List<Stroke>(); foreach(char c in s){ Stroke k; if(!l.Find(c,out k)) throw new Exception("no "+c); r.Add(k);} return r; }
  static int fails=0;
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
    Console.WriteLine("fails "+fails);
    Environment.Exit(fails==0?0:1);
  }
}
