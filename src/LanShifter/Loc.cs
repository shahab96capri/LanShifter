using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace LanShifter
{
    /// <summary>
    /// The interface language. Strings live in Strings/en.xaml and Strings/fa.xaml as s.Name resources;
    /// XAML uses {DynamicResource s.Name} so switching language updates every open window at once.
    /// Persian also flips the layout to right-to-left (the UiFlow resource) and uses Vazirmatn.
    /// </summary>
    internal static class Loc
    {
        public static string Language { get; private set; } = "en";
        public static bool IsRtl => Language == "fa";
        public static FlowDirection Flow => IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        public static event Action Changed;

        public static void Apply(string language)
        {
            Language = language == "fa" ? "fa" : "en";
            var resources = Application.Current.Resources;
            var dict = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Strings/{Language}.xaml") };
            var old = resources.MergedDictionaries.FirstOrDefault(d => d.Contains("s.LanguageCode"));
            if (old != null)
                resources.MergedDictionaries.Remove(old);
            resources.MergedDictionaries.Add(dict);

            resources["UiFlow"] = Flow;
            resources["UiFont"] = IsRtl ? App.PersianUiFont : App.UiFont;
            resources["UiAlign"] = IsRtl ? TextAlignment.Right : TextAlignment.Left;
            Changed?.Invoke();
        }

        /// <summary>The string for a key, or the key itself if it's missing (so a gap is visible, never a crash).</summary>
        public static string T(string key) => Application.Current?.TryFindResource("s." + key) as string ?? key;

        public static string F(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(key), args);

        /// <summary>A date and time in the interface language: the Solar Hijri calendar in Persian.</summary>
        public static string DateTime(DateTime utc)
        {
            var local = utc.ToLocalTime();
            if (!IsRtl)
                return local.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
            var pc = new PersianCalendar();
            string[] months = { "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند" };
            return $"{pc.GetDayOfMonth(local)} {months[pc.GetMonth(local) - 1]} {pc.GetYear(local)}، {local:HH:mm}";
        }

        /// <summary>Right-to-left for text that starts in Arabic script or Hebrew, for showing the person's own text.</summary>
        public static FlowDirection FlowOf(string text)
        {
            foreach (var c in text ?? "")
            {
                if (c >= 0x0590 && c <= 0x08FF || c >= 0xFB1D && c <= 0xFEFF)
                    return FlowDirection.RightToLeft;
                if (char.IsLetter(c))
                    return FlowDirection.LeftToRight;
            }
            return FlowDirection.LeftToRight;
        }

        /// <summary>A text block for the person's own text, in the right font and direction, aligned to the interface's start.</summary>
        public static System.Windows.Controls.TextBlock UserText(string text, double size, Brush brush, FontWeight weight)
        {
            text = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            bool arabic = IsArabicScript(text);
            var flow = FlowOf(text);
            return new System.Windows.Controls.TextBlock
            {
                Text = text,
                FontFamily = FontOf(text),
                FontSize = arabic ? size + 1 : size,
                FontWeight = weight,
                Foreground = brush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FlowDirection = flow,
                // TextAlignment is relative to the block's own direction, so text that runs
                // against the interface is aligned to the far end, which is the interface's start.
                TextAlignment = (flow == FlowDirection.RightToLeft) == IsRtl ? TextAlignment.Left : TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        public static FontFamily FontOf(string text) => IsArabicScript(text) ? App.PersianFont : App.UiFont;

        public static bool IsArabicScript(string s)
        {
            foreach (var c in s ?? "")
                if (c >= 0x0600 && c <= 0x06FF || c >= 0xFB50 && c <= 0xFEFF)
                    return true;
            return false;
        }
    }
}
