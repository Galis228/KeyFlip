"""Generates dict.dat (gzip) for KeyFlip: word frequencies + letter trigrams for en/ru/uk.
Requires: pip install wordfreq.  Usage: python tools/gen_dict.py"""
import gzip, math, collections, os
import wordfreq as w

WORDS = 40000      # dictionary size per language
TRI_WORDS = 100000 # words used for the trigram model
ALPHA = {
    'en': set("abcdefghijklmnopqrstuvwxyz'-"),
    'ru': set("абвгдеёжзийклмнопрстуфхцчшщъыьэюя-"),
    'uk': set("абвгґдеєжзиіїйклмнопрстуфхцчшщьюя'-"),
}

def clean(lang):
    out = []
    for x in w.top_n_list(lang, 130000):
        x = x.replace('’', "'").replace('ʼ', "'")
        if x and all(c in ALPHA[lang] for c in x) and any(c.isalpha() for c in x):
            out.append(x)
    return out

lines = []
for lang in ['en', 'ru', 'uk']:
    words = clean(lang)
    lines.append('#w ' + lang)
    seen = set()
    for x in words[:WORDS]:
        if x in seen: continue
        seen.add(x)
        lines.append('%s\t%d' % (x, round(w.zipf_frequency(x, lang) * 10)))
    tri = collections.Counter()
    for x in words[:TRI_WORDS]:
        f = (10 ** w.zipf_frequency(x, lang)) ** 0.5
        s = '^' + x + '$'
        for i in range(len(s) - 2):
            tri[s[i:i + 3]] += f
    tot = sum(tri.values())
    lines.append('#t ' + lang)
    for k, v in tri.items():
        lp = round(math.log(v / tot) * 10)
        if lp > -170:
            lines.append('%s\t%d' % (k, lp))
dst = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'dict.dat')
with gzip.open(dst, 'wb', 9) as f:
    f.write('\n'.join(lines).encode('utf-8'))
print('written', dst, os.path.getsize(dst))
