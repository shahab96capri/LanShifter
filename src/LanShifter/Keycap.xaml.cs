using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LanShifter
{
    /// <summary>
    /// A dual-legend keycap, like the keyboards sold in Iran with Latin and Persian
    /// printed on every key. It is the whole interface of LanShifter.
    /// </summary>
    public partial class Keycap : UserControl
    {
        public Keycap()
        {
            InitializeComponent();
            LatinLegend.FontFamily = App.UiFont;
            OtherLegend.FontFamily = App.PersianFont;
        }

        public void SetLegends(string first, string second)
        {
            LatinLegend.Text = Legend(first, upper: true);
            OtherLegend.Text = Legend(second, upper: true);
            LatinLegend.FontFamily = IsArabicScript(LatinLegend.Text) ? App.PersianFont : App.UiFont;
            OtherLegend.FontFamily = IsArabicScript(OtherLegend.Text) ? App.PersianFont : App.UiFont;
            OtherLegend.FontSize = IsArabicScript(OtherLegend.Text) ? 17 : 14;
        }

        private static string Legend(string s, bool upper)
        {
            if (string.IsNullOrWhiteSpace(s))
                return "";
            s = s.Trim();
            return upper ? s.ToUpperInvariant() : s;
        }

        internal static bool IsArabicScript(string s)
        {
            foreach (var c in s ?? "")
                if (c >= 0x0600 && c <= 0x06FF || c >= 0xFB50 && c <= 0xFEFF)
                    return true;
            return false;
        }

        public void Hover(bool on) =>
            Sheen.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, Ms(on ? 120 : 220)));

        public void Press(bool down)
        {
            var anim = new DoubleAnimation(down ? 2.5 : 0, Ms(down ? 60 : 160))
            {
                EasingFunction = down ? null : new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut },
            };
            FaceShift.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        /// <summary>The fix landed: the legend of the language you meant swells once and the rim glows.</summary>
        public void Celebrate(bool secondLegend)
        {
            var rim = new DoubleAnimationUsingKeyFrames { Duration = Ms(900) };
            rim.KeyFrames.Add(new EasingDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(MsSpan(140))));
            rim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(MsSpan(900)), new SineEase()));
            Rim.BeginAnimation(OpacityProperty, rim);

            if (App.ReduceMotion)
                return;
            var scale = secondLegend ? OtherScale : LatinScale;
            var pop = new DoubleAnimationUsingKeyFrames { Duration = Ms(420) };
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.32, KeyTime.FromTimeSpan(MsSpan(150)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(MsSpan(420)), new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut }));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }

        /// <summary>A small "no" shake: nothing was changed.</summary>
        public void Shake()
        {
            if (App.ReduceMotion)
                return;
            var shake = new DoubleAnimationUsingKeyFrames { Duration = Ms(320) };
            double[] xs = { -3, 3, -2, 2, -1, 0 };
            for (int i = 0; i < xs.Length; i++)
                shake.KeyFrames.Add(new LinearDoubleKeyFrame(xs[i], KeyTime.FromTimeSpan(MsSpan(50 * (i + 1)))));
            FaceShift.BeginAnimation(TranslateTransform.XProperty, shake);
        }

        private static Duration Ms(int ms) => new Duration(TimeSpan.FromMilliseconds(ms));
        private static TimeSpan MsSpan(int ms) => TimeSpan.FromMilliseconds(ms);
    }
}
