using System.Globalization;
using LanShifter.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanShifter.Tests
{
    public class ConverterTests
    {
        private readonly ITestOutputHelper _out;
        private static readonly KeyboardLayout En = BuiltInLayouts.UsEnglish;
        private static readonly KeyboardLayout Fa = BuiltInLayouts.PersianStandard;
        private static readonly KeyboardLayout FaLegacy = BuiltInLayouts.PersianLegacy;

        public ConverterTests(ITestOutputHelper output) => _out = output;

        private static LayoutConverter EnFa() => new LayoutConverter(new[] { En, Fa });

        private string Fix(LayoutConverter c, string input, KeyboardLayout active = null)
        {
            var r = c.Convert(input, active);
            _out.WriteLine($"{input}  =>  {r.Text}   [{r.From?.Language}->{r.To?.Language}]");
            return r.Text;
        }

        [Theory]
        [InlineData("sghl", "سلام")]
        [InlineData("sghl o,fd?", "سلام خوبی؟")]
        [InlineData("lk hlv,c fi nhka'hi vtjl", "من امروز به دانشگاه رفتم")]
        [InlineData("ld o,hil hdk thdg vh fvhd lk ftvsjd", "می‌خواهم این فایل را برای من بفرستی")]
        [InlineData("]i ofv? ili ]dc o,fi", "چه خبر؟ همه چیز خوبه")]
        public void PersianTypedOnEnglishKeyboard(string typed, string meant)
        {
            Assert.Equal(meant, Fix(EnFa(), typed));
        }

        [Theory]
        [InlineData("من امروز به دانشگاه رفتم")]
        [InlineData("این برنامه خیلی خوب کار می‌کند")]
        [InlineData("کتاب‌ها را روی میز گذاشتم")]
        [InlineData("لطفا این فایل را برای من بفرست")]
        [InlineData("فردا صبح جلسه داریم، دیر نکن!")]
        [InlineData("ایران کشور زیبایی است و مردم مهربانی دارد")]
        public void PersianRoundTrip(string meant)
        {
            var c = EnFa();
            string typed = c.Retype(meant, Fa, En);
            Assert.NotEqual(meant, typed);
            Assert.Equal(meant, Fix(c, typed));
        }

        [Theory]
        [InlineData("hello, how are you today?")]
        [InlineData("please send me the report by friday")]
        [InlineData("the meeting was moved to next week")]
        [InlineData("i think this is a good idea")]
        [InlineData("can you call me when you get home")]
        public void EnglishTypedOnPersianKeyboard(string meant)
        {
            var c = EnFa();
            string typed = c.Retype(meant, En, Fa);
            Assert.NotEqual(meant, typed);
            string fixedText = Fix(c, typed);
            Assert.Equal(meant, fixedText, ignoreCase: true);
            Assert.True(char.IsUpper(fixedText[0]), "the sentence should start with a capital");
        }

        [Fact]
        public void EnglishGetsCapitalI()
        {
            var c = EnFa();
            Assert.Equal("I think so", Fix(c, c.Retype("i think so", En, Fa)));
        }

        [Theory]
        [InlineData("سلام خوبی؟")]
        [InlineData("hello world")]
        [InlineData("من iPhone دارم")]
        [InlineData("Meeting at 5 with Sara, then lunch.")]
        [InlineData("این یک test است")]
        [InlineData("12345 - 678")]
        [InlineData("")]
        public void CorrectTextIsLeftAlone(string text)
        {
            Assert.Equal(text, Fix(EnFa(), text));
        }

        [Fact]
        public void KeepsIntentionalEnglishWordInsideFixedPersianSentence()
        {
            Assert.Equal("من Windows دارم", Fix(EnFa(), "lk Windows nhvl"));
        }

        [Fact]
        public void CapsLockOnStillConverts()
        {
            Assert.Equal("سلام", Fix(EnFa(), "SGHL"));
        }

        [Fact]
        public void FixesOnlyTheMistypedPartOfMixedText()
        {
            Assert.Equal("سلام دوست من", Fix(EnFa(), "سلام n,sj lk"));
        }

        [Fact]
        public void KeepsLatinDigitsByDefault()
        {
            Assert.Equal("ساعت 5 میام", Fix(EnFa(), "shuj 5 ldhl"));
        }

        [Fact]
        public void PreservesLineBreaks()
        {
            Assert.Equal("سلام\r\nخوبی؟", Fix(EnFa(), "sghl\r\no,fd?"));
        }

        [Fact]
        public void LegacyPersianLayoutWorksToo()
        {
            var c = new LayoutConverter(new[] { En, FaLegacy });
            Assert.Equal("سلام خوبی", Fix(c, "sghl o,fd"));
        }

        [Fact]
        public void RussianAndHebrew()
        {
            var c = new LayoutConverter(new[] { En, BuiltInLayouts.Russian, BuiltInLayouts.Hebrew });
            Assert.Equal("привет", Fix(c, "ghbdtn"));
            Assert.Equal("שלום", Fix(c, "akuo"), ignoreCase: true);
        }

        [Fact]
        public void ThreeLayoutsPickTheRightTarget()
        {
            var c = new LayoutConverter(new[] { En, Fa, BuiltInLayouts.Russian });
            Assert.Equal("سلام خوبی؟", Fix(c, "sghl o,fd?"));
            Assert.Equal("привет мир", Fix(c, "ghbdtn vbh"));
        }

        [Fact]
        public void ReportsDirection()
        {
            var r = EnFa().Convert("sghl o,fd");
            Assert.Same(En, r.From);
            Assert.Same(Fa, r.To);
        }

        [Fact]
        public void IsFast()
        {
            var c = EnFa();
            string meant = string.Join(" ", System.Linq.Enumerable.Repeat("من امروز به دانشگاه رفتم و کتاب‌ها را خواندم.", 40));
            string typed = c.Retype(meant, Fa, En);
            c.Convert("warm up");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = c.Convert(typed);
            sw.Stop();
            _out.WriteLine($"{typed.Length} chars in {sw.ElapsedMilliseconds} ms");
            Assert.Equal(meant, r.Text);
            Assert.True(sw.ElapsedMilliseconds < 300);
        }
    }
}
