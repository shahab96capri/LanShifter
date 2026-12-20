using System.Windows.Controls;
using LanShifter.Update;

namespace LanShifter.Pages
{
    public partial class AboutPage : UserControl, IPage
    {
        public AboutPage()
        {
            InitializeComponent();
            OpenRepo.Click += (s, e) => UpdatesPage.OpenUrl(UpdateSource.RepositoryPage.AbsoluteUri);
            OpenReleases.Click += (s, e) => UpdatesPage.OpenUrl(UpdateSource.ReleasesPage.AbsoluteUri);
        }

        public void Refresh()
        {
            Version.Text = Loc.F("VersionLabel", UpdateService.CurrentVersion);
            DataFolder.Text = Loc.F("DataFolder", Settings.Folder);
        }
    }
}
