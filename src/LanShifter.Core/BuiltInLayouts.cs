using System.Collections.Generic;

namespace LanShifter.Core
{
    /// <summary>
    /// Fallback layout tables. On Windows the app reads the real tables of every
    /// installed layout, so these are only used when that fails (and by the tests).
    /// Keys are listed in US order: ` 1-0 - = q-p [ ] \ a-l ; ' z-m , . /
    /// </summary>
    public static class BuiltInLayouts
    {
        public static readonly KeyboardLayout UsEnglish = Build(
            "00000409", "en", "English",
            @"` 1 2 3 4 5 6 7 8 9 0 - = q w e r t y u i o p [ ] \ a s d f g h j k l ; ' z x c v b n m , . /",
            @"~ ! @ # $ % ^ & * ( ) _ + Q W E R T Y U I O P { } | A S D F G H J K L : "" Z X C V B N M < > ?");

        /// <summary>Persian (Standard), ISIRI 9147, KLID 00050429.</summary>
        public static readonly KeyboardLayout PersianStandard = Build(
            "00050429", "fa", "فارسی",
            @"ZWJ ۱ ۲ ۳ ۴ ۵ ۶ ۷ ۸ ۹ ۰ - = ض ص ث ق ف غ ع ه خ ح ج چ \ ش س ی ب ل ا ت ن م ک گ ظ ط ز ر ذ د پ و . /",
            @"÷ ! ٬ ٫ ﷼ ٪ × ، * ) ( ـ + ◌ْ ◌ٌ ◌ٍ ◌ً ◌ُ ◌ِ ◌َ ◌ّ ] [ } { | ؤ ئ ي إ أ آ ة » « : ؛ ك ◌ٓ ژ ◌ٰ ZWNJ ◌ٔ ء > < ؟",
            shiftSpaceZwnj: true);

        /// <summary>Persian (legacy Windows layout), KLID 00000429.</summary>
        public static readonly KeyboardLayout PersianLegacy = Build(
            "00000429", "fa", "فارسی",
            @"÷ ۱ ۲ ۳ ۴ ۵ ۶ ۷ ۸ ۹ ۰ - = ض ص ث ق ف غ ع ه خ ح ج چ پ ش س ی ب ل ا ت ن م ک گ ظ ط ز ر ذ د ئ و . /",
            @"× ! @ # $ % ^ & * ) ( _ + ◌ً ◌ٌ ◌ٍ ريال ، ؛ , ] [ \ } { | ◌َ ◌ُ ◌ِ ◌ّ ۀ آ ـ « » : ؛ ة ي ژ ؤ إ أ ء < > ؟",
            shiftSpaceZwnj: true);

        public static readonly KeyboardLayout Arabic101 = Build(
            "00000401", "ar", "العربية",
            @"ذ 1 2 3 4 5 6 7 8 9 0 - = ض ص ث ق ف غ ع ه خ ح ج د \ ش س ي ب ل ا ت ن م ك ط ئ ء ؤ ر لا ى ة و ز ظ",
            @"◌ّ ! @ # $ % ^ & * ) ( _ + ◌َ ◌ً ◌ُ ◌ٌ لإ إ ‘ ÷ × ؛ < > | ◌ِ ◌ٍ ] [ لأ أ ـ ، / : "" ~ ◌ْ } { لآ آ ’ , . ؟");

        public static readonly KeyboardLayout Russian = Build(
            "00000419", "ru", "Русский",
            @"ё 1 2 3 4 5 6 7 8 9 0 - = й ц у к е н г ш щ з х ъ \ ф ы в а п р о л д ж э я ч с м и т ь б ю .",
            @"Ё ! "" № ; % : ? * ( ) _ + Й Ц У К Е Н Г Ш Щ З Х Ъ / Ф Ы В А П Р О Л Д Ж Э Я Ч С М И Т Ь Б Ю ,");

        public static readonly KeyboardLayout Hebrew = Build(
            "0000040D", "he", "עברית",
            @"; 1 2 3 4 5 6 7 8 9 0 - = / ' ק ר א ט ו ן ם פ ] [ \ ש ד ג כ ע י ח ל ך ף , ז ס ב ה נ מ צ ת ץ .",
            @"~ ! @ # $ % ^ & * ) ( _ + Q W E R T Y U I O P } { | A S D F G H J K L : "" Z X C V B N M > < ?");

        public static IReadOnlyList<KeyboardLayout> All { get; } = new[]
        {
            UsEnglish, PersianStandard, PersianLegacy, Arabic101, Russian, Hebrew,
        };

        /// <summary>The fallback table for a Windows KLID or language, if there is one.</summary>
        public static KeyboardLayout Find(string klidOrLanguage)
        {
            foreach (var l in All)
                if (string.Equals(l.Id, klidOrLanguage, System.StringComparison.OrdinalIgnoreCase))
                    return l;
            foreach (var l in All)
                if (l.Language == klidOrLanguage)
                    return l;
            return null;
        }

        private static KeyboardLayout Build(string id, string lang, string name, string normal, string shifted, bool shiftSpaceZwnj = false)
        {
            var layout = KeyboardLayout.FromRows(id, lang, name, normal, shifted);
            if (shiftSpaceZwnj)
                layout.Add(new KeyStroke(ScanCodes.Space, Mods.Shift), "\u200C");
            return layout;
        }
    }
}
