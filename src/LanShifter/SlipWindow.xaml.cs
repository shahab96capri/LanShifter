using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LanShifter
{
    internal enum SlipTone
    {
        Fixed,
        Quiet,
        Problem,
    }

    /// <summary>The small slip that slides out of the key to show what happened.</summary>
    public partial class SlipWindow : Window
    {
        private readonly DispatcherTimer _timer = new DispatcherTimer();

        public SlipWindow()
        {
            InitializeComponent();
            Sub.FontFamily = App.UiFont;
            _timer.Tick += (s, e) => FadeOut();
            SourceInitialized += (s, e) => Native.MakeNoActivate(new WindowInteropHelper(this).Handle);
        }

        internal void Show(Rect cap, string main, string sub, SlipTone tone, double seconds = 0)
        {
            bool rtl = Keycap.IsArabicScript(main) || ContainsHebrew(main);
            Main.Text = main;
            Main.FontFamily = Keycap.IsArabicScript(main) ? App.PersianFont : App.UiFont;
            Main.FontWeight = tone == SlipTone.Fixed ? FontWeights.SemiBold : FontWeights.Medium;
            Main.FontSize = tone == SlipTone.Fixed ? 15 : 13.5;
            Main.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            Main.Foreground = (Brush)FindResource(tone == SlipTone.Fixed ? "Gold" : tone == SlipTone.Problem ? "Pom" : "Moon");
            Sub.Text = sub;

            if (!IsVisible)
            {
                Opacity = 0;
                base.Show();
            }
            UpdateLayout();

            // Slide out of the key's right side, or its left side near the screen edge.
            var area = SystemParameters.WorkArea;
            double width = ActualWidth;
            bool right = cap.Right + width - Body.Margin.Left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth;
            Left = right ? cap.Right - Body.Margin.Left + 6 : cap.Left - width + Body.Margin.Right - 6;
            Top = cap.Top + (cap.Height - (ActualHeight - Body.Margin.Top - Body.Margin.Bottom)) / 2 - Body.Margin.Top - 2;
            Main.HorizontalAlignment = right ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            Sub.HorizontalAlignment = Main.HorizontalAlignment;

            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
            if (!App.ReduceMotion)
                Shift.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(right ? -10 : 10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

            _timer.Stop();
            _timer.Interval = TimeSpan.FromSeconds(seconds > 0 ? seconds : Math.Min(5, 2.2 + main.Length * 0.04));
            _timer.Start();
        }

        internal void HideNow()
        {
            _timer.Stop();
            BeginAnimation(OpacityProperty, null);
            Hide();
        }

        private void FadeOut()
        {
            _timer.Stop();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(280));
            fade.Completed += (s, e) => { if (Opacity == 0) Hide(); };
            BeginAnimation(OpacityProperty, fade);
        }

        private static bool ContainsHebrew(string s)
        {
            foreach (var c in s)
                if (c >= 0x0590 && c <= 0x05FF)
                    return true;
            return false;
        }
    }
}
