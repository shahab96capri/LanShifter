using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LanShifter.Core;

namespace LanShifter.Pages
{
    public partial class DictionaryPage : UserControl, IPage
    {
        private string _language;

        public DictionaryPage()
        {
            InitializeComponent();
            AddButton.Click += (s, e) => Add();
            WordBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) Add(); };
            WordBox.TextChanged += (s, e) =>
            {
                WordHint.Visibility = WordBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                WordBox.FlowDirection = Loc.FlowOf(WordBox.Text);
                WordBox.FontFamily = Loc.FontOf(WordBox.Text);
                // Guess the language from the script being typed, among the installed keyboards.
                var guess = GuessLanguage(WordBox.Text);
                if (guess != null && guess != _language)
                    SelectLanguage(guess);
            };
        }

        /// <summary>Languages that have a language model and an installed keyboard.</summary>
        private static string[] Choices =>
            App.Instance.Fixer.Layouts.Select(l => l.Language).Where(l => LanguageModels.Available.Contains(l)).Distinct().ToArray();

        private static string GuessLanguage(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            bool arabic = Loc.IsArabicScript(text);
            var choices = Choices;
            if (arabic)
                return choices.FirstOrDefault(l => l == "fa") ?? choices.FirstOrDefault(l => l == "ar" || l == "ur");
            char first = text.Trim()[0];
            if (first < 0x250)
                return choices.FirstOrDefault(l => l == "en") ?? choices.FirstOrDefault(l => l != "fa" && l != "ar" && l != "ur" && l != "ru" && l != "uk" && l != "bg" && l != "el" && l != "he");
            return null;
        }

        private void SelectLanguage(string lang)
        {
            _language = lang;
            foreach (RadioButton r in Languages.Children)
                r.IsChecked = (string)r.Tag == lang;
        }

        private void Add()
        {
            var result = App.Instance.Dictionary.Add(WordBox.Text, _language);
            string key;
            switch (result)
            {
                case PersonalDictionary.AddResult.Added: key = "WordAdded"; break;
                case PersonalDictionary.AddResult.AlreadyThere: key = "WordExists"; break;
                case PersonalDictionary.AddResult.HasSpaces: key = "WordHasSpaces"; break;
                case PersonalDictionary.AddResult.TooLong: key = "WordTooLong"; break;
                case PersonalDictionary.AddResult.UnknownLanguage: key = "WordPickLanguage"; break;
                default: key = "WordEmpty"; break;
            }
            Feedback.Text = Loc.T(key);
            Feedback.Foreground = (Brush)FindResource(result == PersonalDictionary.AddResult.Added ? "Success" : "Warning");
            Feedback.Visibility = Visibility.Visible;
            if (result == PersonalDictionary.AddResult.Added)
            {
                WordBox.Clear();
                Refresh();
            }
            WordBox.Focus();
        }

        public void Refresh()
        {
            var choices = Choices;
            Languages.Children.Clear();
            foreach (var lang in choices)
            {
                var layout = App.Instance.Fixer.Layouts.First(l => l.Language == lang);
                var r = new RadioButton
                {
                    Style = (Style)FindResource("Segment"),
                    GroupName = "WordLanguage",
                    Tag = lang,
                    Padding = new Thickness(12, 4, 12, 4),
                    Content = Rows.UserText(layout.DisplayName, 12.5, (Brush)FindResource("Text"), FontWeights.Medium),
                    Margin = new Thickness(0, 0, 6, 6),
                };
                r.Checked += (s, e) => _language = (string)((RadioButton)s).Tag;
                Languages.Children.Add(r);
            }
            if (_language == null || !choices.Contains(_language))
                _language = choices.FirstOrDefault(l => l == "fa") ?? choices.FirstOrDefault();
            SelectLanguage(_language);

            var words = App.Instance.Dictionary.Words;
            List.Children.Clear();
            foreach (var w in words)
            {
                var word = w;
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var tag = new Border { Style = (Style)FindResource("Tag"), Child = new TextBlock { Text = word.Language.ToUpperInvariant() }, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                var text = Rows.UserText(word.Word, 14, (Brush)FindResource("Text"), FontWeights.Medium);
                var del = Rows.IconButton("\uE74D", Loc.T("Delete"), () => { App.Instance.Dictionary.Remove(word); Refresh(); });
                Grid.SetColumn(text, 1);
                Grid.SetColumn(del, 2);
                grid.Children.Add(tag);
                grid.Children.Add(text);
                grid.Children.Add(del);
                var row = new Border { Style = (Style)FindResource("Row"), Child = grid };
                row.MouseEnter += (s, e) => row.Background = (Brush)FindResource("Well");
                row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                List.Children.Add(row);
            }
            Empty.Visibility = words.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Count.Text = words.Count == 0 ? "" : Loc.F("WordCount", words.Count);
        }
    }
}
