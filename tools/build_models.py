"""Builds the compact word-frequency models LanShifter uses to recognise languages.

Each model is a gzip'd UTF-8 text file: one "word<TAB>zipf" line per word, most
frequent first. Data comes from the `wordfreq` package (pip install wordfreq).
Run:  python tools/build_models.py src/LanShifter.Core/Models
"""
import gzip, os, sys
from wordfreq import top_n_list, zipf_frequency

LANGS = {  # language -> number of words to keep
    "en": 40000, "fa": 40000, "ar": 20000, "ur": 12000, "ru": 20000, "uk": 12000,
    "bg": 10000, "de": 15000, "fr": 15000, "es": 15000, "it": 12000, "pt": 12000,
    "tr": 12000, "he": 15000, "pl": 12000, "nl": 10000, "el": 10000, "sv": 10000,
}

def norm(lang, w):
    if lang == "fa":
        w = w.replace("\u064a", "\u06cc").replace("\u0643", "\u06a9")
    return w

out = sys.argv[1]
os.makedirs(out, exist_ok=True)
for lang, n in LANGS.items():
    seen, lines = set(), []
    for w in top_n_list(lang, n):
        w2 = norm(lang, w)
        if not any(ch.isalpha() for ch in w2) or w2 in seen:
            continue
        seen.add(w2)
        lines.append(f"{w2}\t{zipf_frequency(w, lang):.2f}")
    data = ("\n".join(lines) + "\n").encode("utf-8")
    with gzip.open(os.path.join(out, f"{lang}.lm.gz"), "wb", 9) as f:
        f.write(data)
    print(lang, len(lines))
