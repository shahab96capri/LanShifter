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
    /// LanShifter.exe --render-ui &lt;folder&gt;: renders the floating key, the result card and the settings panel,
    /// in English and Persian, at 100 %, 150 % and 200 % scaling, to PNG files, then exits. Used by CI to review
    /// the interface; it uses sample data and never touches the person's settings.
    /// </summary>
    internal static class UiRenderer
    {
        private static readonly double[] Scales = { 1.0, 1.5, 2.0 };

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
                    RenderPanel(folder, lang);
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
                app.Shutdown();
            }
        }

        private static void RenderPanel(string folder, string lang)
        {
            var app = App.Instance;
            var release = GitHubRelease.Parse(
                "{\"tag_name\":\"v" + Bump(UpdateService.CurrentVersion) + "\",\"name\":\"LanShifter\",\"draft\":false,\"prerelease\":false," +
                "\"html_url\":\"https://github.com/shahab96capri/LanShifter/releases\",\"published_at\":\"2026-12-20T10:00:00Z\",\"assets\":[]," +
                "\"body\":\"## What's new\\n- Faster fixes for long lines\\n- **Persian** interface polish\"}");

            var current = GitHubRelease.Parse(
                "{\"tag_name\":\"v" + UpdateService.CurrentVersion + "\",\"name\":\"LanShifter\",\"draft\":false,\"prerelease\":false," +
                "\"html_url\":\"https://github.com/shahab96capri/LanShifter/releases\",\"published_at\":\"2026-12-20T10:00:00Z\",\"assets\":[],\"body\":\"\"}");

            // A sample last fix, made by the real converter.
            var en = Core.BuiltInLayouts.UsEnglish;
            var fa = Core.BuiltInLayouts.PersianStandard;
            app.Fixer.Last = new Core.LayoutConverter(new[] { en, fa }).Convert(Typed("سلام من می‌خواهم", true), en);

            var states = new (string, UpdateStage, double)[]
            {
                ("", UpdateStage.UpToDate, 0),
                ("update-available", UpdateStage.Available, 0),
                ("update-downloading", UpdateStage.Downloading, 0.46),
                ("update-failed", UpdateStage.Failed, 0),
            };
            foreach (var (suffix, stage, progress) in states)
            {
                app.Updates.Preview(stage, stage == UpdateStage.UpToDate ? current : release, progress);
                var panel = new PanelWindow { ShowActivated = false, Left = -30000, Top = 0 };
                panel.Refresh();
                panel.Show();
                panel.UpdateLayout();
                foreach (var scale in Scales)
                {
                    string name = $"{lang}-{(int)(scale * 100)}-panel{(suffix.Length > 0 ? "-" + suffix : "")}.png";
                    Save((FrameworkElement)panel.Content, scale, Path.Combine(folder, name));
                }
                panel.Dismiss();
            }
            app.Updates.Preview(UpdateStage.Idle, null, 0);
            app.Fixer.Last = null;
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
                ("fixed", () => card.Show(new Rect(-30000, 0, 46, 46), CardTone.Fixed, Loc.T("FixedOk"), Loc.F("FixedDirection", "English", "فارسی"), "sghl", "سلام")),
                ("fixed-long", () => card.Show(new Rect(-30000, 0, 46, 46), CardTone.Fixed, Loc.T("FixedOk"), Loc.F("FixedDirection", "فارسی", "English"), Typed("are you going out", false), "are you going out")),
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
