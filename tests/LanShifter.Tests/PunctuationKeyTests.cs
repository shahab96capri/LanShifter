using LanShifter.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanShifter.Tests
{
    /// <summary>
    /// Keys that type punctuation on the English layout but letters on Persian ones:
    /// ; → ک   , → و   ' → گ   [ → ج   ] → چ   (and \ → پ on the legacy layout).
    /// They must count as letters of the Persian word, not as punctuation around an English one.
    /// </summary>
    public class PunctuationKeyTests
    {
        private readonly ITestOutputHelper _out;
        private static readonly KeyboardLayout En = BuiltInLayouts.UsEnglish;
        private static readonly KeyboardLayout Fa = BuiltInLayouts.PersianStandard;
        private static readonly KeyboardLayout FaLegacy = BuiltInLayouts.PersianLegacy;

        public PunctuationKeyTests(ITestOutputHelper output) => _out = output;

        private string Fix(LayoutConverter c, string input)
        {
            var r = c.Convert(input);
            _out.WriteLine($"{input}  =>  {r.Text}   [{r.From?.Language}->{r.To?.Language}]");
            return r.Text;
        }

        public static TheoryData<string, string> Words => new TheoryData<string, string>
        {
            // The reported words.
            { ";,n;", "کودک" },
            { ";vhs", "کراس" },
            // ; at the start, inside and at the end.
            { ";jhf", "کتاب" },
            { ";hv", "کار" },
            { ";ad", "کشی" },
            { "fhk;", "بانک" },
            { "d;", "یک" },
            // , as و.
            { ",hrud", "واقعی" },
            { ",v,n", "ورود" },
            { "lv,v", "مرور" },
            // ' as گ, [ as ج, ] as چ.
            { "'hc", "گاز" },
            { "'vl", "گرم" },
            { "nhka'hi", "دانشگاه" },
            { "[hk", "جان" },
            { "[hd", "جای" },
            { "[ak", "جشن" },
            { "]hd", "چای" },
        };

        [Theory]
        [MemberData(nameof(Words))]
        public void LoneWord(string typed, string meant)
        {
            if (meant.Length == 0)
                return;
            Assert.Equal(meant, Fix(new LayoutConverter(new[] { En, Fa }), typed));
        }

        [Theory]
        [MemberData(nameof(Words))]
        public void LoneWordWithBothPersianLayoutsInstalled(string typed, string meant)
        {
            if (meant.Length == 0)
                return;
            Assert.Equal(meant, Fix(new LayoutConverter(new[] { En, FaLegacy, Fa }), typed));
        }

        [Theory]
        [InlineData(";,n; lk", "کودک من")]
        [InlineData("lk ;vhs nhvl", "من کراس دارم")]
        [InlineData("d; ;jhf o,hknl", "یک کتاب خواندم")]
        [InlineData(";,n;hk nv ;,]i vtjkn", "کودکان در کوچه رفتند")]
        [InlineData("hdk ;hv ,hrud o,f hsj", "این کار واقعی خوب است")]
        public void InASentence(string typed, string meant)
        {
            Assert.Equal(meant, Fix(new LayoutConverter(new[] { En, Fa }), typed));
        }

        [Theory]
        [InlineData("hello ;,n;", "hello کودک")]
        [InlineData("my ;vhs is here", "my کراس is here")]
        public void LoneMistypedWordInEnglishText(string typed, string meant)
        {
            Assert.Equal(meant, Fix(new LayoutConverter(new[] { En, Fa }), typed));
        }

        [Theory]
        [InlineData("کودک")]
        [InlineData("کراس")]
        [InlineData("کودکان در کوچه بازی می‌کنند")]
        [InlineData("گاهی وقت‌ها چای می‌خوریم")]
        public void PersianRoundTripThroughPunctuationKeys(string meant)
        {
            var c = new LayoutConverter(new[] { En, Fa });
            string typed = c.Retype(meant, Fa, En);
            Assert.Equal(meant, Fix(c, typed));
        }

        [Theory]
        [InlineData("a,")]
        [InlineData("I,")]
        [InlineData("Hello, world; how are you?")]
        [InlineData("(see below)")]
        [InlineData("don't")]
        [InlineData("'hello'")]
        [InlineData("the students' books")]
        [InlineData("#tag @name")]
        [InlineData("the 2nd one")]
        [InlineData("Yes; no, maybe.")]
        [InlineData("کودک، خانه؛ کتاب.")]
        [InlineData("«سلام»")]
        [InlineData("«سلام دنیا» گفت")]
        [InlineData("(see the report) and [note: call me]")]
        [InlineData("he said \"hello there\" and 'bye now'")]
        [InlineData("این (کتاب خوب) است")]
        public void RealPunctuationStaysAsItIs(string text)
        {
            Assert.Equal(text, Fix(new LayoutConverter(new[] { En, Fa }), text));
        }
    }
}
