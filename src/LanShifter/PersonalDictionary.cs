using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LanShifter.Core;

namespace LanShifter
{
    internal sealed class DictionaryWord
    {
        public string Language { get; set; }
        public string Word { get; set; }
    }

    /// <summary>
    /// Words the person adds (names, brands, jargon) so LanShifter recognises them as real words of a language.
    /// Kept in %APPDATA%\LanShifter\dictionary.txt as "language&lt;TAB&gt;word" lines.
    /// </summary>
    internal sealed class PersonalDictionary
    {
        public const int MaxWordLength = 48;
        private readonly string _path;
        private readonly List<DictionaryWord> _words = new List<DictionaryWord>();

        public PersonalDictionary(string folder)
        {
            _path = Path.Combine(folder, "dictionary.txt");
            Load();
            Apply();
        }

        public event Action Changed;

        public IReadOnlyList<DictionaryWord> Words => _words;

        public enum AddResult { Added, Empty, TooLong, HasSpaces, AlreadyThere, UnknownLanguage }

        public AddResult Add(string word, string language)
        {
            word = (word ?? "").Trim();
            if (word.Length == 0)
                return AddResult.Empty;
            if (word.Length > MaxWordLength)
                return AddResult.TooLong;
            if (word.Any(char.IsWhiteSpace))
                return AddResult.HasSpaces;
            if (!LanguageModels.Available.Contains(language))
                return AddResult.UnknownLanguage;
            string norm = LanguageModels.NormalizeWord(word, language);
            if (_words.Any(w => w.Language == language && LanguageModels.NormalizeWord(w.Word, language) == norm))
                return AddResult.AlreadyThere;
            _words.Insert(0, new DictionaryWord { Language = language, Word = word });
            Save();
            Apply();
            return AddResult.Added;
        }

        public void Remove(DictionaryWord word)
        {
            if (_words.Remove(word))
            {
                Save();
                Apply();
            }
        }

        private void Apply()
        {
            foreach (var lang in LanguageModels.Available)
                LanguageModels.Bundled.SetPersonalWords(lang, _words.Where(w => w.Language == lang).Select(w => w.Word));
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_path))
                    return;
                foreach (var line in File.ReadLines(_path, Encoding.UTF8))
                {
                    var p = line.Split('\t');
                    if (p.Length == 2 && p[1].Trim().Length > 0 && LanguageModels.Available.Contains(p[0]))
                        _words.Add(new DictionaryWord { Language = p[0], Word = p[1].Trim() });
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Diagnostics.Log("Couldn't read the personal dictionary: " + e.Message);
            }
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.WriteAllLines(_path, _words.Select(w => w.Language + "\t" + w.Word), new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Diagnostics.Log("Couldn't save the personal dictionary: " + e.Message);
            }
            Changed?.Invoke();
        }
    }
}
