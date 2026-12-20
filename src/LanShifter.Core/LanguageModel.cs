using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace LanShifter.Core
{
    /// <summary>
    /// A small statistical picture of one language: its most frequent words and a
    /// letter-pair (bigram) model for judging words that are not in the list.
    /// </summary>
    public sealed class LanguageModel
    {
        private const char Boundary = '\u0001';
        private readonly Dictionary<string, float> _zipf;
        private readonly Dictionary<int, float> _bigramLogP = new Dictionary<int, float>();
        private readonly Dictionary<char, float> _unseenAfter = new Dictionary<char, float>();
        private readonly HashSet<char> _alphabet = new HashSet<char>();
        private float _mean;
        private float _std = 1f;

        public LanguageModel(string language, IEnumerable<KeyValuePair<string, float>> words)
        {
            Language = language;
            _zipf = new Dictionary<string, float>(StringComparer.Ordinal);
            foreach (var kv in words)
                if (!_zipf.ContainsKey(kv.Key))
                    _zipf[kv.Key] = kv.Value;
            Train();
        }

        public string Language { get; }

        public int WordCount => _zipf.Count;

        /// <summary>Zipf frequency given to the person's own dictionary words: as common as everyday words.</summary>
        public const float PersonalZipf = 5.0f;

        private volatile HashSet<string> _personal = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Zipf frequency (roughly 1 to 8) of a known word, or null.</summary>
        public float? Frequency(string word) =>
            _zipf.TryGetValue(word, out var z) ? Math.Max(z, _personal.Contains(word) ? PersonalZipf : 0f)
            : _personal.Contains(word) ? PersonalZipf : (float?)null;

        /// <summary>
        /// Words from the person's dictionary (names, jargon) that count as known words of this language.
        /// Expects words already normalised with <see cref="LanguageModels.NormalizeWord"/>.
        /// </summary>
        public void SetPersonalWords(IEnumerable<string> words) =>
            _personal = new HashSet<string>(words ?? new string[0], StringComparer.Ordinal);

        public bool InAlphabet(char c) => _alphabet.Contains(c);

        /// <summary>
        /// How typical the word's letter sequence is for this language, in standard
        /// deviations from the average real word (0 = typical, below -2 = unusual).
        /// </summary>
        public float Plausibility(string word)
        {
            if (word.Length == 0)
                return 0;
            return (AverageLogP(word) - _mean) / _std;
        }

        private float AverageLogP(string word)
        {
            float sum = 0;
            char prev = Boundary;
            foreach (var c in word)
            {
                sum += LogP(prev, c);
                prev = c;
            }
            sum += LogP(prev, Boundary);
            return sum / (word.Length + 1);
        }

        private float LogP(char a, char b)
        {
            if (_bigramLogP.TryGetValue((a << 16) | b, out var lp))
                return lp;
            return _unseenAfter.TryGetValue(a, out var u) ? u : -14f;
        }

        private void Train()
        {
            var pair = new Dictionary<int, double>();
            var first = new Dictionary<char, double>();
            foreach (var kv in _zipf)
            {
                // Weight by frequency, but gently, so rare words still teach spelling.
                double w = Math.Max(0.5, kv.Value - 1.0);
                char prev = Boundary;
                foreach (var c in kv.Key)
                {
                    _alphabet.Add(c);
                    Add(pair, first, prev, c, w);
                    prev = c;
                }
                Add(pair, first, prev, Boundary, w);
            }

            int v = _alphabet.Count + 1;
            const double alpha = 0.05;
            foreach (var kv in pair)
            {
                char a = (char)(kv.Key >> 16);
                _bigramLogP[kv.Key] = (float)Math.Log((kv.Value + alpha) / (first[a] + alpha * v));
            }
            foreach (var kv in first)
                _unseenAfter[kv.Key] = (float)Math.Log(alpha / (kv.Value + alpha * v));

            // Calibrate: how do real words of this language score?
            double s = 0, s2 = 0;
            int n = 0;
            foreach (var w in _zipf.Keys)
            {
                if (w.Length < 2)
                    continue;
                double x = AverageLogP(w);
                s += x;
                s2 += x * x;
                n++;
            }
            if (n > 1)
            {
                _mean = (float)(s / n);
                _std = (float)Math.Max(0.05, Math.Sqrt(Math.Max(0, s2 / n - (s / n) * (s / n))));
            }
        }

        private static void Add(Dictionary<int, double> pair, Dictionary<char, double> first, char a, char b, double w)
        {
            int key = (a << 16) | b;
            pair.TryGetValue(key, out var p);
            pair[key] = p + w;
            first.TryGetValue(a, out var f);
            first[a] = f + w;
        }

        /// <summary>Reads a model in the "word&lt;TAB&gt;zipf" gzip format made by tools/build_models.py.</summary>
        public static LanguageModel Load(string language, Stream gzip)
        {
            var words = new List<KeyValuePair<string, float>>();
            using (var z = new GZipStream(gzip, CompressionMode.Decompress))
            using (var reader = new StreamReader(z, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int tab = line.IndexOf('\t');
                    if (tab <= 0)
                        continue;
                    float.TryParse(line.Substring(tab + 1), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var zipf);
                    words.Add(new KeyValuePair<string, float>(line.Substring(0, tab), zipf));
                }
            }
            return new LanguageModel(language, words);
        }
    }

    /// <summary>Loads the bundled language models on first use.</summary>
    public sealed class LanguageModels
    {
        private readonly ConcurrentDictionary<string, Lazy<LanguageModel>> _models =
            new ConcurrentDictionary<string, Lazy<LanguageModel>>();

        public static LanguageModels Bundled { get; } = new LanguageModels();

        public static IReadOnlyCollection<string> Available { get; } = new[]
        {
            "en", "fa", "ar", "ur", "ru", "uk", "bg", "de", "fr", "es", "it", "pt", "tr", "he", "pl", "nl", "el", "sv",
        };

        public LanguageModel Get(string language)
        {
            if (string.IsNullOrEmpty(language))
                return null;
            return _models.GetOrAdd(language, l => new Lazy<LanguageModel>(() =>
            {
                var model = LoadBundled(l);
                if (model != null && _personal.TryGetValue(l, out var words))
                    model.SetPersonalWords(words);
                return model;
            })).Value;
        }

        private static LanguageModel LoadBundled(string language)
        {
            var asm = typeof(LanguageModels).Assembly;
            var stream = asm.GetManifestResourceStream($"LanShifter.Core.Models.{language}.lm.gz");
            if (stream == null)
                return null;
            using (stream)
                return LanguageModel.Load(language, stream);
        }

        private readonly ConcurrentDictionary<string, string[]> _personal = new ConcurrentDictionary<string, string[]>();

        /// <summary>
        /// Sets the person's own words for a language. They are applied to the model now if it is loaded,
        /// or when it loads.
        /// </summary>
        public void SetPersonalWords(string language, IEnumerable<string> words)
        {
            if (string.IsNullOrEmpty(language))
                return;
            var list = new List<string>();
            foreach (var w in words ?? new string[0])
            {
                string n = NormalizeWord(w, language);
                if (n.Length > 0)
                    list.Add(n);
            }
            _personal[language] = list.ToArray();
            if (_models.TryGetValue(language, out var lazy) && lazy.IsValueCreated)
                lazy.Value?.SetPersonalWords(list);
        }

        /// <summary>The form words are looked up in: lower case, typographic apostrophe folded, Arabic yeh and kaf as Persian in "fa".</summary>
        public static string NormalizeWord(string word, string language)
        {
            string w = (word ?? "").Trim().ToLowerInvariant().Replace('\u2019', '\'');
            if (language == "fa")
                w = w.Replace('\u064A', '\u06CC').Replace('\u0643', '\u06A9');
            return w;
        }

        /// <summary>Loads models in the background so the first click is instant.</summary>
        public void Warm(IEnumerable<string> languages)
        {
            foreach (var l in languages)
                System.Threading.Tasks.Task.Run(() => Get(l));
        }
    }
}
