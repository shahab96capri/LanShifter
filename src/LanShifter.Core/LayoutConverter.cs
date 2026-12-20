using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace LanShifter.Core
{
    /// <summary>The outcome of fixing one piece of text.</summary>
    public sealed class Conversion
    {
        public string Original { get; internal set; }
        public string Text { get; internal set; }
        public bool Changed => !string.Equals(Original, Text, StringComparison.Ordinal);

        /// <summary>The layout the text was typed with (for the part that changed most).</summary>
        public KeyboardLayout From { get; internal set; }

        /// <summary>The layout the person meant to use.</summary>
        public KeyboardLayout To { get; internal set; }

        public override string ToString() => Changed ? $"{From?.Language}→{To?.Language}: {Text}" : "(unchanged)";
    }

    /// <summary>
    /// Re-types text on a different keyboard layout and keeps the version that reads
    /// as real language. Works on whole sentences: it decides per stretch of text,
    /// then per word, so intentional words in another language survive.
    /// </summary>
    public sealed class LayoutConverter
    {
        private const char Zwnj = '\u200C';
        private readonly KeyboardLayout[] _layouts;
        private readonly LanguageModels _models;

        public LayoutConverter(IEnumerable<KeyboardLayout> layouts, LanguageModels models = null)
        {
            _layouts = layouts.Where(l => l != null && l.KeyCount > 0).Take(63).ToArray();
            _models = models ?? LanguageModels.Bundled;
        }

        public IReadOnlyList<KeyboardLayout> Layouts => _layouts;

        /// <summary>When false (the default), ASCII digits stay ASCII even if the target layout types ۱۲۳.</summary>
        public bool ConvertLatinDigits { get; set; }

        public Conversion Convert(string text, KeyboardLayout activeLayout = null)
        {
            var result = new Conversion { Original = text ?? "", Text = text ?? "" };
            if (string.IsNullOrEmpty(text) || _layouts.Length < 2)
                return result;

            var output = new StringBuilder(text.Length + 8);
            var tally = new Dictionary<(KeyboardLayout, KeyboardLayout), int>();

            foreach (var run in Segment(text))
            {
                string piece = text.Substring(run.Start, run.Length);
                if (run.Mask == 0 || run.Mask == AllMask)
                {
                    output.Append(piece);
                    continue;
                }

                var fixedRun = FixRun(piece, run.Mask, activeLayout, out var from, out var to, out int changedChars);
                output.Append(fixedRun);
                if (from != null && changedChars > 0)
                {
                    tally.TryGetValue((from, to), out var n);
                    tally[(from, to)] = n + changedChars;
                }
            }

            result.Text = output.ToString();
            if (tally.Count > 0)
            {
                var top = tally.OrderByDescending(kv => kv.Value).First().Key;
                result.From = top.Item1;
                result.To = top.Item2;
            }
            return result;
        }

        // ---------------------------------------------------------------- segmentation

        private ulong AllMask => _layouts.Length >= 64 ? ulong.MaxValue : (1UL << _layouts.Length) - 1;

        private struct Run
        {
            public int Start, Length;
            public ulong Mask;
        }

        private ulong MaskOf(char c)
        {
            if (IsSpace(c))
                return AllMask;
            ulong m = 0;
            for (int i = 0; i < _layouts.Length; i++)
                if (_layouts[i].CanProduce(c))
                    m |= 1UL << i;
            return m;
        }

        private static bool IsSpace(char c) => c != Zwnj && char.IsWhiteSpace(c);

        /// <summary>Splits text into stretches that a single layout could have typed.</summary>
        private List<Run> Segment(string text)
        {
            var masks = text.Select(MaskOf).ToArray();
            var runs = new List<Run>();
            int start = 0;
            ulong cur = AllMask;

            for (int i = 0; i < text.Length; i++)
            {
                ulong m = masks[i];
                if (m == AllMask)
                    continue;

                if (m == 0)
                {
                    Close(start, i, cur);
                    runs.Add(new Run { Start = i, Length = 1, Mask = 0 });
                    start = i + 1;
                    cur = AllMask;
                    continue;
                }

                if ((cur & m) != 0)
                {
                    cur &= m;
                    continue;
                }

                // Conflict: start the new stretch at the beginning of the current word if we can.
                int wordStart = i;
                while (wordStart > start && !IsSpace(text[wordStart - 1]))
                    wordStart--;
                ulong carried = m;
                for (int k = wordStart; k < i; k++)
                    carried &= masks[k];
                if (wordStart > start && carried != 0)
                {
                    Close(start, wordStart, MaskBetween(masks, start, wordStart));
                    start = wordStart;
                    cur = carried;
                }
                else
                {
                    Close(start, i, cur);
                    start = i;
                    cur = m;
                }
            }
            Close(start, text.Length, cur);
            return runs;

            void Close(int s, int e, ulong mask)
            {
                if (e > s)
                    runs.Add(new Run { Start = s, Length = e - s, Mask = mask });
            }
        }

        private ulong MaskBetween(ulong[] masks, int s, int e)
        {
            ulong m = AllMask;
            for (int k = s; k < e; k++)
                m &= masks[k];
            return m;
        }

        // ---------------------------------------------------------------- deciding a run

        private sealed class Token
        {
            public string Text;
            public bool IsSpace;
            public Score Keep;
        }

        private struct Score
        {
            public float Value;
            public float Weight;
            public bool Known;   // a dictionary word
            public bool HasEvidence => Weight > 0;
        }

        private sealed class Candidate
        {
            public KeyboardLayout From, To;
            public string[] Words;
            public Score[] Scores;
            public float Gain, Weight;
            public float Average => Weight > 0 ? Gain / Weight : 0;

            // The same totals without words the person clearly typed on purpose ("Windows").
            public float OtherGain, OtherWeight;
            public int Protected, WithEvidence;
            public float OtherAverage => OtherWeight > 0 ? OtherGain / OtherWeight : 0;

            public bool ShouldConvert =>
                Average > 0.6f && Gain > 1.2f
                || Protected * 2 < WithEvidence && OtherAverage > 1.5f && OtherGain > 3f;
        }

        private string FixRun(string piece, ulong mask, KeyboardLayout active,
            out KeyboardLayout from, out KeyboardLayout to, out int changedChars)
        {
            from = to = null;
            changedChars = 0;

            var tokens = Tokenize(piece);
            var words = tokens.Where(t => !t.IsSpace).ToList();
            if (words.Count == 0)
                return piece;

            var sources = Enumerable.Range(0, _layouts.Length).Where(i => (mask & (1UL << i)) != 0).Select(i => _layouts[i]).ToList();
            var sourceLangs = sources.Select(s => s.Language).Distinct().ToList();

            foreach (var w in words)
                w.Keep = Best(sourceLangs.Select(l => ScoreWord(w.Text, l)));

            Candidate best = null;
            var seen = new HashSet<string>();
            foreach (var s in sources)
            {
                foreach (var t in _layouts)
                {
                    if (t == s || t.Language == s.Language || _models.Get(t.Language) == null)
                        continue;
                    var c = Evaluate(words, s, t, active);
                    string signature = t.Language + "\u0000" + string.Join("\u0000", c.Words);
                    if (!seen.Add(signature))
                        continue;
                    if (best == null || Rank(c) > Rank(best))
                        best = c;
                }
            }
            if (best == null)
                return piece;

            bool convertRun = best.ShouldConvert;
            var outWords = new string[words.Count];
            for (int i = 0; i < words.Count; i++)
            {
                var keep = words[i].Keep;
                var conv = best.Scores[i];
                bool convert;
                if (convertRun)
                {
                    // Keep a real word the person clearly meant (a brand or a term) inside a fixed sentence.
                    bool intentional = IsIntentional(words[i], conv);
                    convert = !intentional;
                }
                else
                {
                    // A lone mistyped word inside otherwise fine text.
                    // Letters are counted on the converted side too: ";,n;" is one letter typed but "کودک" is four.
                    convert = conv.Known && conv.Value >= 3.4f && keep.Value < -1.5f
                              && Math.Max(Letters(words[i].Text), Letters(best.Words[i])) >= 3;
                }
                outWords[i] = convert ? best.Words[i] : words[i].Text;
                if (convert && outWords[i] != words[i].Text)
                    changedChars += words[i].Text.Length;
            }

            if (changedChars == 0)
                return piece;

            from = best.From;
            to = best.To;

            var sb = new StringBuilder(piece.Length + 4);
            int wi = 0;
            foreach (var tk in tokens)
            {
                if (tk.IsSpace)
                {
                    sb.Append(tk.Text);
                    continue;
                }
                sb.Append(outWords[wi]);
                wi++;
            }

            string fixedText = sb.ToString();
            return Polish(fixedText, best.From, best.To);
        }

        private Candidate Evaluate(List<Token> words, KeyboardLayout s, KeyboardLayout t, KeyboardLayout active)
        {
            var c = new Candidate { From = s, To = t, Words = new string[words.Count], Scores = new Score[words.Count] };
            for (int i = 0; i < words.Count; i++)
            {
                string w = words[i].Text;
                string mapped = Retype(w, s, t);
                var score = ScoreWord(mapped, t.Language);

                // Caps Lock was probably on: "SGHL" means the same keys as "sghl".
                if (IsAllUpper(w))
                {
                    string lowered = Retype(w.ToLower(CultureInfo.InvariantCulture), s, t);
                    var ls = ScoreWord(lowered, t.Language);
                    if (ls.Value > score.Value)
                    {
                        mapped = lowered;
                        score = ls;
                    }
                }

                c.Words[i] = mapped;
                c.Scores[i] = score;

                var keep = words[i].Keep;
                float weight = Math.Max(keep.Weight, score.Weight);
                if (weight <= 0)
                    continue;
                float keepV = keep.HasEvidence ? keep.Value : 0;
                float convV = score.HasEvidence ? score.Value : 0;
                c.Gain += weight * (convV - keepV);
                c.Weight += weight;
                c.WithEvidence++;
                if (IsIntentional(words[i], score))
                {
                    c.Protected++;
                }
                else
                {
                    c.OtherGain += weight * (convV - keepV);
                    c.OtherWeight += weight;
                }
            }

            // The layout that is active right now is the most likely one the text was typed with.
            if (active != null && (active.Id == s.Id || active.Handle != 0 && active.Handle == s.Handle))
                c.Gain += 0.15f * c.Weight;
            return c;
        }

        private static float Rank(Candidate c) => Math.Max(c.Average, c.ShouldConvert ? c.OtherAverage : float.MinValue);

        private static bool IsIntentional(Token word, Score converted) =>
            word.Keep.Known && word.Keep.Value >= 3.2f && !converted.Known && converted.Value < 1f && Letters(word.Text) >= 3;

        private static Score Best(IEnumerable<Score> scores)
        {
            Score best = default;
            bool any = false;
            foreach (var s in scores)
            {
                if (!s.HasEvidence)
                    continue;
                if (!any || s.Value > best.Value)
                    best = s;
                any = true;
            }
            return best;
        }

        // ---------------------------------------------------------------- retyping

        /// <summary>Presses, on layout <paramref name="to"/>, the same keys that typed <paramref name="text"/> on <paramref name="from"/>.</summary>
        public string Retype(string text, KeyboardLayout from, KeyboardLayout to)
        {
            var sb = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (IsSpace(c))
                {
                    sb.Append(c);
                    i++;
                    continue;
                }

                bool done = false;
                for (int len = Math.Min(from.MaxOutputLength, text.Length - i); len >= 1 && !done; len--)
                {
                    string piece = text.Substring(i, len);
                    if (!from.TryGetStroke(piece, out var stroke))
                        continue;
                    string typed = TypeOn(to, stroke);
                    if (typed == null)
                        continue;
                    if (!ConvertLatinDigits && piece.Length == 1 && piece[0] >= '0' && piece[0] <= '9'
                        && !(typed.Length == 1 && typed[0] >= '0' && typed[0] <= '9'))
                        typed = piece;
                    if (typed == "\u200C" && to.Language != "fa")
                        typed = " ";
                    sb.Append(typed);
                    i += len;
                    done = true;
                }

                if (!done)
                {
                    sb.Append(c);
                    i++;
                }
            }
            return sb.ToString();
        }

        private static string TypeOn(KeyboardLayout layout, KeyStroke stroke)
        {
            if (layout.TryType(stroke, out var s))
                return s;
            // Shift+Space and other modifier combos that the target lacks fall back to the bare key.
            if (stroke.Mods != Mods.None && layout.TryType(new KeyStroke(stroke.ScanCode, Mods.None), out s) && stroke.ScanCode == ScanCodes.Space)
                return s;
            return null;
        }

        // ---------------------------------------------------------------- scoring

        private static bool IsWordChar(char c)
        {
            if (c == Zwnj || c == '\'' || c == '’')
                return true;
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            return char.IsLetter(c) || cat == UnicodeCategory.NonSpacingMark || cat == UnicodeCategory.SpacingCombiningMark;
        }

        private static int Letters(string s) => s.Count(char.IsLetter);

        private static bool IsAllUpper(string s)
        {
            int letters = 0;
            foreach (var c in s)
            {
                if (!char.IsLetter(c))
                    continue;
                if (!char.IsUpper(c))
                    return false;
                letters++;
            }
            return letters >= 2;
        }

        private static string Core(string word)
        {
            int a = 0, b = word.Length;
            while (a < b && !char.IsLetter(word[a]))
                a++;
            while (b > a && !(char.IsLetter(word[b - 1]) || CharUnicodeInfo.GetUnicodeCategory(word[b - 1]) == UnicodeCategory.NonSpacingMark))
                b--;
            return word.Substring(a, b - a);
        }

        /// <summary>
        /// The part of a word that is scored. Only punctuation that can really stand outside a word is
        /// left out: opening marks before it ("(salam", "«salam»") and closing or sentence punctuation
        /// after it ("salam,", "salam;"). Everything else stays in and counts against the word, so keys
        /// that type punctuation on one layout and letters on another are judged as what they are:
        /// ";,n;" is not the English word "n" with some punctuation around it, it is "کودک" typed on the
        /// English layout. Without this, ";vhs" was read as "vhs" and ";,n;" as "n", both real English
        /// words, and the Persian word was never written.
        /// </summary>
        private static string ScoredPart(string word, LanguageModel model)
        {
            int a = 0, b = word.Length;
            while (a < b && !char.IsLetter(word[a]) && CanOpenWord(word, a))
                a++;

            int end = b;
            while (end > a && !(char.IsLetter(word[end - 1]) || CharUnicodeInfo.GetUnicodeCategory(word[end - 1]) == UnicodeCategory.NonSpacingMark))
                end--;

            // A single letter followed by punctuation ("d;", "n,") is only a word with punctuation when that
            // letter is a word of its own, like English "a" and "I" or Persian "و".
            if (end < b && end > a)
            {
                string body = word.Substring(a, end - a);
                if (body.Count(char.IsLetter) == 1 && !(model.Frequency(body.ToLowerInvariant()) >= LoneLetterWordZipf))
                    end = b;
            }
            return word.Substring(a, end - a);
        }

        /// <summary>Zipf frequency above which a one-letter token is a real word (English a 7.4, i 7.1; next is s 5.9).</summary>
        private const float LoneLetterWordZipf = 6.5f;

        /// <summary>
        /// Whether the non-letter at <paramref name="i"/> can sit in front of a word without being part of it.
        /// Closing marks and sentence punctuation (, ; : ! ? ) ] } and their Persian forms) never start a
        /// word. Opening brackets and quotes, and an apostrophe, only count as outside the word when the
        /// word also closes them ('quoted', (note), «سلام»). Digits and symbols such as # @ $ can.
        /// </summary>
        private static bool CanOpenWord(string word, int i)
        {
            char c = word[i];
            if (c == '\'' || c == '‘' || c == '’')
                return ClosedLater(word, i, '\'', '’');
            switch (CharUnicodeInfo.GetUnicodeCategory(c))
            {
                case UnicodeCategory.ClosePunctuation:
                case UnicodeCategory.FinalQuotePunctuation:
                    return false;
                case UnicodeCategory.OpenPunctuation:
                case UnicodeCategory.InitialQuotePunctuation:
                    // "[hk" is "جان" typed on the English layout, "[note]" is a note in brackets.
                    return ClosedLater(word, i, Closer(c), Closer(c));
                case UnicodeCategory.OtherPunctuation:
                    return c == '"' && ClosedLater(word, i, '"', '"')
                        || c == '#' || c == '@' || c == '%' || c == '&' || c == '*' || c == '¿' || c == '¡' || c == '.' || c == '/';
                default:
                    return true;
            }
        }

        /// <summary>
        /// Whether an opening bracket or quote is closed later in the same word ("(note)", "'quoted'").
        /// In "(see below)" the "(" then counts as one unusual character of "(see", which is fine: the
        /// English reading still wins, because the Persian one is not a word either.
        /// </summary>
        private static bool ClosedLater(string word, int i, char closer, char altCloser)
        {
            for (int k = i + 1; k < word.Length; k++)
                if (word[k] == closer || word[k] == altCloser)
                    return true;
            return false;
        }

        private static char Closer(char opener)
        {
            switch (opener)
            {
                case '(': return ')';
                case '[': return ']';
                case '{': return '}';
                case '«': return '»';
                case '‹': return '›';
                case '“': return '”';
                case '„': return '“';
                case '‚': return '‘';
                default: return opener;
            }
        }

        private static string Normalize(string word, string lang)
        {
            string w = word.ToLowerInvariant().Replace('’', '\'');
            if (lang == "fa")
                w = w.Replace('\u064A', '\u06CC').Replace('\u0643', '\u06A9');
            return w;
        }

        private Score ScoreWord(string word, string lang)
        {
            var model = _models.Get(lang);
            if (model == null)
                return default;
            string core = ScoredPart(word, model);
            if (core.Length == 0)
                return default;

            string w = Normalize(core, lang);
            int letters = w.Count(ch => ch != Zwnj);
            float weight = 0.6f + 0.4f * Math.Min(letters, 6);

            // Punctuation outside the word, like "salam," is fine; inside, like "ldo;k", it is a strong hint.
            int foreign = 0;
            foreach (var ch in w)
                if (ch != Zwnj && !IsWordChar(ch) || IsWordChar(ch) && ch != Zwnj && !model.InAlphabet(ch))
                    foreign++;

            var freq = model.Frequency(w);
            if (freq.HasValue)
                return new Score { Value = 2.0f + 0.4f * freq.Value, Weight = weight, Known = true };

            if (w.IndexOf(Zwnj) >= 0)
            {
                var parts = w.Split(Zwnj).Where(p => p.Length > 0).ToArray();
                var joined = model.Frequency(string.Concat(parts));
                if (joined.HasValue)
                    return new Score { Value = 1.8f + 0.35f * joined.Value, Weight = weight, Known = true };
                if (parts.Length > 1 && parts.All(p => model.Frequency(p).HasValue))
                    return new Score { Value = 1.6f + 0.3f * parts.Min(p => model.Frequency(p).Value), Weight = weight, Known = true };
            }
            else if (lang == "fa" && w.Length >= 4)
            {
                // Persian often writes "میخواهم" for "می‌خواهم".
                foreach (var prefix in new[] { "نمی", "می" })
                    if (w.StartsWith(prefix, StringComparison.Ordinal) && model.Frequency(prefix + Zwnj + w.Substring(prefix.Length)) is float z)
                        return new Score { Value = 1.8f + 0.35f * z, Weight = weight, Known = true };
            }

            float plaus = model.Plausibility(w.Replace(Zwnj.ToString(), ""));
            plaus = Math.Max(-6f, Math.Min(1f, plaus));
            float value = plaus * 0.8f - 1.0f - 4.0f * foreign / Math.Max(1, letters);
            return new Score { Value = value, Weight = weight, Known = false };
        }

        private static List<Token> Tokenize(string piece)
        {
            var list = new List<Token>();
            int i = 0;
            while (i < piece.Length)
            {
                bool space = IsSpace(piece[i]);
                int j = i;
                while (j < piece.Length && IsSpace(piece[j]) == space)
                    j++;
                list.Add(new Token { Text = piece.Substring(i, j - i), IsSpace = space });
                i = j;
            }
            return list;
        }

        // ---------------------------------------------------------------- polishing

        private static readonly string[] PersianPrefixes = { "می", "نمی" };
        private static readonly string[] PersianSuffixes = { "ها", "های", "هایی", "هایم", "هایت", "هایش", "هایمان", "هایتان", "هایشان", "ای", "ام", "اید", "ایم", "اند" };

        /// <summary>Fixes what keys alone cannot carry: Persian half-spaces, English capitals.</summary>
        private string Polish(string text, KeyboardLayout from, KeyboardLayout to)
        {
            if (to.Language == "fa")
                return JoinPersianHalfSpaces(text);

            bool targetHasCase = text.Any(char.IsLower);
            bool sourceCaseless = from.Language == "fa" || from.Language == "ar" || from.Language == "he" || from.Language == "ur";
            if (!targetHasCase || !sourceCaseless)
                return text;

            var chars = text.ToCharArray();
            bool sentenceStart = true;
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (char.IsLetter(c))
                {
                    if (sentenceStart)
                        chars[i] = char.ToUpper(c, CultureInfo.InvariantCulture);
                    sentenceStart = false;
                }
                else if (c == '.' || c == '!' || c == '?')
                {
                    sentenceStart = true;
                }
            }
            string result = new string(chars);
            if (to.Language == "en")
                result = System.Text.RegularExpressions.Regex.Replace(result, @"(?<![\p{L}'])i(?=$|[^\p{L}])", "I");
            return result;
        }

        private string JoinPersianHalfSpaces(string text)
        {
            var model = _models.Get("fa");
            var tokens = Tokenize(text);
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < tokens.Count; i++)
            {
                var t = tokens[i];
                bool singleSpace = t.IsSpace && t.Text == " " && i > 0 && i + 1 < tokens.Count;
                if (singleSpace)
                {
                    string left = tokens[i - 1].Text, right = tokens[i + 1].Text;
                    string coreRight = Core(right), coreLeft = Core(left);
                    bool prefix = PersianPrefixes.Contains(left) && coreRight.Length >= 2 && coreRight == right.TrimEnd('.', '،', '؟', '!', '؛');
                    bool suffix = PersianSuffixes.Contains(coreRight) && coreLeft.Length >= 2
                                  && (coreRight.StartsWith("ها", StringComparison.Ordinal) || model?.Frequency(coreLeft + Zwnj + coreRight) != null)
                                  || coreRight == "ی" && right == "ی" && coreLeft.EndsWith("ه", StringComparison.Ordinal); // ezafe: خانه‌ی
                    if (prefix || suffix)
                    {
                        sb.Append(Zwnj);
                        continue;
                    }
                }
                sb.Append(t.Text);
            }
            return sb.ToString();
        }
    }
}
