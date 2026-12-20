using LanShifter.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanShifter.Tests
{
    public class PersonalDictionaryTests
    {
        private readonly ITestOutputHelper _out;
        private static readonly KeyboardLayout En = BuiltInLayouts.UsEnglish;
        private static readonly KeyboardLayout Fa = BuiltInLayouts.PersianStandard;

        public PersonalDictionaryTests(ITestOutputHelper output) => _out = output;

        [Theory]
        [InlineData("fa", "ژیکسوا", false)]  // a made-up Persian name (letter statistics already favour it)
        [InlineData("en", "qwzrtx", true)]    // made-up English jargon: left as Persian gibberish without the dictionary
        public void PersonalWordsAreRecognised(string lang, string word, bool onlyWithDictionary)
        {
            var models = new LanguageModels();
            var converter = new LayoutConverter(new[] { En, Fa }, models);
            var (intended, other) = lang == "fa" ? (Fa, En) : (En, Fa);
            string typed = converter.Retype(word, intended, other);

            var before = converter.Convert(typed, other).Text;
            models.SetPersonalWords(lang, new[] { word });
            var after = converter.Convert(typed, other).Text;
            _out.WriteLine($"{typed}: before {before}, after {after}");

            Assert.Equal(word, after, ignoreCase: true); // the converter capitalises a sentence start
            if (onlyWithDictionary)
                Assert.NotEqual(word.ToLowerInvariant(), before.ToLowerInvariant());
            Assert.Equal(LanguageModel.PersonalZipf, models.Get(lang).Frequency(LanguageModels.NormalizeWord(word, lang)));
        }

        [Fact]
        public void WordsAreNormalisedAndCanBeRemoved()
        {
            var models = new LanguageModels();
            models.SetPersonalWords("fa", new[] { " كتابخانه‌اي " }); // Arabic kaf and yeh
            var fa = models.Get("fa");
            Assert.NotNull(fa.Frequency("کتابخانه‌ای"));
            models.SetPersonalWords("en", new[] { "Kubectl" });
            Assert.Equal(LanguageModel.PersonalZipf, models.Get("en").Frequency("kubectl"));
            models.SetPersonalWords("en", new string[0]);
            Assert.Null(models.Get("en").Frequency("kubectl"));
        }

        [Fact]
        public void PersonalWordsDontLowerAKnownWordsFrequency()
        {
            var models = new LanguageModels();
            float the = models.Get("en").Frequency("the").Value;
            models.SetPersonalWords("en", new[] { "the" });
            Assert.Equal(the, models.Get("en").Frequency("the"));
        }
    }
}
