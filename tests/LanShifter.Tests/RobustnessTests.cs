using LanShifter.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanShifter.Tests
{
    /// <summary>Text that is already right must never be touched; mistyped text must come back.</summary>
    public class RobustnessTests
    {
        private readonly ITestOutputHelper _out;
        public RobustnessTests(ITestOutputHelper o) => _out = o;

        private static readonly LayoutConverter C = new LayoutConverter(new[] { BuiltInLayouts.UsEnglish, BuiltInLayouts.PersianStandard });

        public static TheoryData<string> English => new TheoryData<string>
        {
            "Thx! See u tmrw at the gym", "lol ok", "brb", "My username is shahab_96", "OK", "Hi",
            "Zxcvbnm is a weird password", "Kubernetes clusters on AWS", "Let's grab coffee @ Starbucks",
            "https://github.com/user/repo", "rm -rf node_modules && npm i", "The quick brown fox jumps over the lazy dog.",
            "Hmm, idk what u mean", "teh wrod is mispeled", "Tehran", "Mohammad and Fatemeh arrived yesterday",
            "x = y + 2", "C:\\Users\\shahab\\Desktop", "email me at someone@example.com",
        };

        public static TheoryData<string> Persian => new TheoryData<string>
        {
            "چطوری؟", "مرسی عزیزم", "باشه", "ممنون از لطفت", "خداحافظ", "دیروز با علی رفتیم سینما",
            "نمی‌دونم چی بگم", "قیمت دلار امروز چنده؟", "کتابخانه‌ی مرکزی", "اوکی", "ایول",
            "کجایی؟ زنگ بزن", "تهران، خیابان ولیعصر", "یه سوال داشتم",
        };

        [Theory, MemberData(nameof(English))]
        public void EnglishStays(string text) => Same(text);

        [Theory, MemberData(nameof(Persian))]
        public void PersianStays(string text) => Same(text);

        [Theory, MemberData(nameof(Persian))]
        public void PersianComesBack(string meant)
        {
            string typed = C.Retype(meant, BuiltInLayouts.PersianStandard, BuiltInLayouts.UsEnglish);
            var r = C.Convert(typed);
            _out.WriteLine($"{typed} => {r.Text}");
            Assert.Equal(meant.Replace("\u200C", ""), r.Text.Replace("\u200C", ""));
        }

        [Theory]
        [InlineData("see you tomorrow at the gym")]
        [InlineData("thanks a lot")]
        [InlineData("where are you")]
        [InlineData("ok")]
        [InlineData("password")]
        [InlineData("download the file from google drive")]
        public void EnglishComesBack(string meant)
        {
            string typed = C.Retype(meant, BuiltInLayouts.UsEnglish, BuiltInLayouts.PersianStandard);
            var r = C.Convert(typed);
            _out.WriteLine($"{typed} => {r.Text}");
            Assert.Equal(meant, r.Text, ignoreCase: true);
        }

        private void Same(string text)
        {
            var r = C.Convert(text);
            _out.WriteLine($"{text} => {r.Text}");
            Assert.Equal(text, r.Text);
        }
    }
}
