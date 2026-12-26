using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Properties;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    /// <summary>Avalonia port of Forms.Helpers.FeedbackBox.</summary>
    public partial class FeedbackBox : Window
    {
        public FeedbackBox()
        {
            InitializeComponent();
            SettingsUi.BindCheck(NeverShowCheck, x => x.MiscFeedbackNagNeverShow, this);
        }

        public static async Task ShowFeedbackBoxAsync(Window? owner, bool showDisableCheckbox)
        {
            var box = new FeedbackBox();
            box.NeverShowCheck.IsVisible = showDisableCheckbox;
            box.NeverShowCheck.IsEnabled = showDisableCheckbox;
            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await box.ShowDialog(owner);
            }
            else
            {
                var tcs = new TaskCompletionSource<bool>();
                box.Closed += (_, _) => tcs.TrySetResult(true);
                box.Show();
                await tcs.Task;
            }

            Settings.Default.SettingBinder.SendUpdates(box);
            Settings.Default.SettingBinder.RemoveHandlers(box);
        }

        private void OnSendFeedbackClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.SubmitFeedbackLink);

        private void OnRateClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.ReviewLink);

        private void OnTwitterClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.TwitterLink);

        private void OnGithubNewIssueClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.GithubNewIssueLink);

        private void OnGithubIssuesClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.GithubIssuesLink);

        private void OnTranslateClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.TranslateLink);

        private void OnDonateClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.DonateLink);

        private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
    }
}
