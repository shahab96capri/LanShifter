using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LanShifter.Update;

namespace LanShifter
{
    /// <summary>
    /// LanShifter.exe --render-ui &lt;folder&gt;: renders every page and widget state, in English and Persian, at
    /// 100 %, 150 % and 200 % scaling, to PNG files, then exits. Used by CI to review the interface; it uses
    /// sample data and never touches the person's settings, history or dictionary.
    /// </summary>
    internal static class UiRenderer
    {
        private static readonly double[] Scales = { 1.0, 1.5, 2.0 };
        private static readonly string[] Pages = { "Dashboard", "Settings", "Dictionary", "History", "Shortcuts", "Updates", "About" };
        private static string _samples;

        public static string SampleFolder()
        {
            if (_samples != null)
                return _samples;
            _samples = Path.Combine(Path.GetTempPath(), "LanShifter-preview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_samples);
            var now = DateTime.UtcNow;
            string Row(int minutesAgo, string a, string b, string from, string to) =>
                string.Join("\t", now.AddMinutes(-minutesAgo).ToString("o", CultureInfo.InvariantCulture), a, b, from, to);
            File.WriteAllLines(Path.Combine(_samples, "history.tsv"), new[]
            {
                Row(3, Typed("سلام من می‌خواهم", true), "سلام من می‌خواهم", "English", "Persian"),
                Row(6, Typed("برنامه کار می‌کنم", true), "برنامه کار می‌کنم", "English", "Persian"),
                Row(9, Typed("good morning", false), "Good morning", "Persian", "English"),
                Row(60 * 26, "lk Windows nhvl", "من Windows دارم", "English", "Persian"),
            }, new UTF8Encoding(false));
            File.WriteAllLines(Path.Combine(_samples, "dictionary.txt"), new[] { "fa\tکیانوش", "en\tkubectl", "fa\tلن‌شیفتر" }, new UTF8Encoding(false));
            return _samples;
        }

        /// <summary>What the text looks like when typed with the other keyboard on (the sample "mistake").</summary>
        private static string Typed(string intended, bool persian)
        {
            var en = Core.BuiltInLayouts.UsEnglish;
            var fa = Core.BuiltInLayouts.PersianStandard;
            var converter = new Core.LayoutConverter(new[] { en, fa });
            return persian ? converter.Retype(intended, fa, en) : converter.Retype(intended, en, fa);
        }

        public static void Run(string folder)
        {
            App.RenderingPreviews = true;
            Directory.CreateDirectory(folder);
            var app = App.Instance;
            try
            {
                foreach (var lang in new[] { "en", "fa" })
                {
                    app.Settings.UiLanguage = lang;
                    Loc.Apply(lang);
                    RenderMain(folder, lang);
                    RenderWidget(folder, lang);
                }
                Console.WriteLine("Rendered to " + folder);
            }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(folder, "render-error.txt"), e.ToString());
                Environment.ExitCode = 1;
            }
            finally
            {
                try { Directory.Delete(SampleFolder(), true); } catch (Exception) { }
                app.Shutdown();
            }
        }

        private static void RenderMain(string folder, string lang)
        {
            var app = App.Instance;
            var release = GitHubRelease.Parse(
                "{\"tag_name\":\"v" + Bump(UpdateService.CurrentVersion) + "\",\"name\":\"LanShifter\",\"draft\":false,\"prerelease\":false," +
                "\"html_url\":\"https://github.com/shahab96capri/LanShifter/releases\",\"published_at\":\"2026-12-20T10:00:00Z\",\"assets\":[]," +
                "\"body\":\"## What's new\\n- A new look for the floating key and the main window\\n- **Persian** interface\\n- Automatic updates from GitHub releases\"}");

            var window = new MainWindow { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = 0 };
            window.Show();
            foreach (var page in Pages)
            {
                var states = page == "Updates"
                    ? new (string, UpdateStage, double)[] { ("available", UpdateStage.Available, 0), ("downloading", UpdateStage.Downloading, 0.46), ("failed", UpdateStage.Failed, 0), ("uptodate", UpdateStage.UpToDate, 0) }
                    : new (string, UpdateStage, double)[] { ("", UpdateStage.Idle, 0) };
                foreach (var (suffix, stage, progress) in states)
                {
                    app.Updates.Preview(stage, stage == UpdateStage.UpToDate ? null : release, progress);
                    window.Navigate(page);
                    foreach (var scale in Scales)
                    {
                        window.Width = 1060;
                        window.Height = 720;
                        window.UpdateLayout();
                        // Tall pages are captured whole.
                        var host = (FrameworkElement)window.FindName("PageHost");
                        host.Measure(new Size(1060 - 250 - 16 - 54, double.PositiveInfinity));
                        window.Height = Math.Max(720, host.DesiredSize.Height + 52 + 4 + 16 + 52);
                        window.UpdateLayout();
                        string name = $"{lang}-{(int)(scale * 100)}-main-{page.ToLowerInvariant()}{(suffix.Length > 0 ? "-" + suffix : "")}.png";
                        Save((FrameworkElement)window.Content, scale, Path.Combine(folder, name));
                        // Windows caps a window at the screen's height, so a page taller than
                        // that is also captured scrolled to its end.
                        var scroller = (ScrollViewer)window.FindName("Scroller");
                        if (scroller.ScrollableHeight > 0)
                        {
                            scroller.ScrollToBottom();
                            window.UpdateLayout();
                            Save((FrameworkElement)window.Content, scale, Path.Combine(folder, name.Replace(".png", "-end.png")));
                            scroller.ScrollToTop();
                            window.UpdateLayout();
                        }
                    }
                }
            }
            app.Updates.Preview(UpdateStage.Idle, null, 0);
            window.Hide();
        }

        private static void RenderWidget(string folder, string lang)
        {
            var app = App.Instance;
            var key = new KeyWindow(app.Settings, app.Fixer) { Left = -30000, Top = 0 };
            key.Show();
            key.UpdateLayout();
            var card = new CardWindow();
            var cases = new List<(string, Action)>
            {
                ("fixed", () => card.Show(new Rect(-30000, 0, 46, 46), CardTone.Fixed, Loc.T("FixedOk"), Loc.F("FixedDirection", "English", "Persian"), "sghl", "سلام")),
                ("fixed-long", () => card.Show(new Rect(-30000, 0, 46, 46), CardTone.Fixed, Loc.T("FixedOk"), Loc.F("FixedDirection", "Persian", "English"), Typed("are you going out", false), "are you going out")),
                ("info", () => card.Show(new Rect(-30000, 0, 46, 46), CardTone.Info, Loc.T("SelectFirst"), Loc.T("SelectFirstDetail"))),
                ("problem", () => card.Show(new Rect(-30000, 0, 46, 46), CardTone.Problem, Loc.T("StatusNeedKeyboards"), Loc.T("StatusNeedKeyboardsDetail"))),
            };
            foreach (var scale in Scales)
            {
                Save((FrameworkElement)key.Content, scale, Path.Combine(folder, $"{lang}-{(int)(scale * 100)}-widget-key.png"));
                foreach (var (name, show) in cases)
                {
                    show();
                    card.BeginAnimation(UIElement.OpacityProperty, null);
                    card.UpdateLayout();
                    Save((FrameworkElement)card.Content, scale, Path.Combine(folder, $"{lang}-{(int)(scale * 100)}-widget-card-{name}.png"));
                }
            }
            card.HideNow();
            card.Close();
            key.Close();
        }

        private static string Bump(SemVersion v) => $"{v.Major}.{v.Minor + 1}.0";

        /// <summary>Renders an element over the app background at a scale factor, like Windows display scaling.</summary>
        private static void Save(FrameworkElement element, double scale, string path)
        {
            double w = Math.Ceiling(element.ActualWidth + element.Margin.Left + element.Margin.Right);
            double h = Math.Ceiling(element.ActualHeight + element.Margin.Top + element.Margin.Bottom);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x0B, 0x10, 0x26)), null, new Rect(0, 0, w, h));
                // An absolute viewbox pins the element's own layout box, so shadows and glows
                // that reach past it (into the margin) can't shift the picture.
                var brush = new VisualBrush(element)
                {
                    Stretch = Stretch.Fill,
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(-element.Margin.Left, -element.Margin.Top, w, h),
                };
                dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
            }
            var bmp = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path))
                png.Save(f);
        }
    }
}
