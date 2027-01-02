using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Functions.Ratings;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    public partial class RatingPopup : Window
    {
        private UninstallerRating _result = UninstallerRating.Unknown;

        public RatingPopup()
        {
            InitializeComponent();
        }

        public RatingPopup(string applicationName) : this()
        {
            Title = "Rate " + applicationName;
            TitleText.Text = applicationName;
            Icon = Core.AppInfo.LoadWindowIcon();
        }

        public static async Task<UninstallerRating> ShowRateDialogAsync(Window? owner, string applicationName)
        {
            var window = new RatingPopup(applicationName);
            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
                await window.ShowDialog(owner);
            else
                window.Show();
            return window._result;
        }

        private void OnGoodClick(object? sender, RoutedEventArgs e)
        {
            _result = UninstallerRating.Good;
            Close();
        }

        private void OnNeutralClick(object? sender, RoutedEventArgs e)
        {
            _result = UninstallerRating.Neutral;
            Close();
        }

        private void OnBadClick(object? sender, RoutedEventArgs e)
        {
            _result = UninstallerRating.Bad;
            Close();
        }

        private void OnCancelClick(object? sender, RoutedEventArgs e)
        {
            _result = UninstallerRating.Unknown;
            Close();
        }
    }
}
