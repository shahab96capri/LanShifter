using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LanShifter.Pages
{
    /// <summary>Rows built in code for lists whose items come from the person's data.</summary>
    internal static class Rows
    {
        private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
        private static Style StyleOf(string key) => (Style)Application.Current.FindResource(key);

        /// <summary>A text the person typed or got back, in its own script and direction, trimmed to one line.</summary>
        public static TextBlock UserText(string text, double size, Brush brush, FontWeight weight)
        {
            text = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            bool arabic = Loc.IsArabicScript(text);
            return new TextBlock
            {
                Text = text,
                FontFamily = Loc.FontOf(text),
                FontSize = arabic ? size + 1 : size,
                FontWeight = weight,
                Foreground = brush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FlowDirection = Loc.FlowOf(text),
                // TextAlignment is relative to the block's own direction, so text that runs
                // against the interface is aligned to the far end, which is the interface's start.
                TextAlignment = (Loc.FlowOf(text) == FlowDirection.RightToLeft) == Loc.IsRtl ? TextAlignment.Left : TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = text.Length > 40 ? text : null,
            };
        }

        public static TextBlock Icon(string glyph, double size, Brush brush) => new TextBlock
        {
            Text = glyph,
            Style = StyleOf("Icon"),
            FontSize = size,
            Foreground = brush,
        };

        public static Button IconButton(string glyph, string tip, Action onClick)
        {
            var b = new Button { Content = glyph, Style = StyleOf("IconButton"), ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (s, e) => onClick();
            return b;
        }

        /// <summary>original → fixed · time · copy (· delete).</summary>
        public static FrameworkElement History(HistoryEntry entry, bool compact, Action onDelete = null)
        {
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            // Shared sizes keep the arrows lined up from row to row; the list sets the scope.
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "HistoryWhen" });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "HistoryCopy" });
            if (onDelete != null)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "HistoryDelete" });

            var original = UserText(entry.Original, 13.5, Res("Text2"), FontWeights.Normal);
            var arrow = Icon(Loc.IsRtl ? "\uE72B" : "\uE72A", 12, Res("Text2"));
            arrow.HorizontalAlignment = HorizontalAlignment.Center;
            arrow.Opacity = 0.7;
            var fixedText = UserText(entry.Fixed, 14, Res("Text"), FontWeights.Medium);

            var when = new TextBlock
            {
                Text = Loc.When(entry.Time),
                Style = StyleOf("Caption"),
                TextWrapping = TextWrapping.NoWrap,
                Margin = new Thickness(12, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (!compact && !string.IsNullOrEmpty(entry.From))
                when.Text = Loc.F("FixedDirection", entry.From, entry.To) + " · " + when.Text;

            var copy = IconButton("\uE8C8", Loc.T("Copy"), () =>
            {
                try { Clipboard.SetText(entry.Fixed ?? ""); }
                catch (Exception e) { Diagnostics.Log("Copy failed: " + e.Message); }
            });

            Grid.SetColumn(arrow, 1);
            Grid.SetColumn(fixedText, 2);
            Grid.SetColumn(when, 3);
            Grid.SetColumn(copy, 4);
            grid.Children.Add(original);
            grid.Children.Add(arrow);
            grid.Children.Add(fixedText);
            grid.Children.Add(when);
            grid.Children.Add(copy);
            if (onDelete != null)
            {
                var del = IconButton("\uE74D", Loc.T("Delete"), onDelete);
                Grid.SetColumn(del, 5);
                grid.Children.Add(del);
            }

            var row = new Border { Style = StyleOf("Row"), Child = grid };
            row.MouseEnter += (s, e) => row.Background = Res("Well");
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            return row;
        }
    }
}
