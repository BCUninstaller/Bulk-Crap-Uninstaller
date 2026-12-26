using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    /// <summary>Avalonia port of Forms.Helpers.NewsPopup.</summary>
    public partial class NewsPopup : Window
    {
        public NewsPopup()
        {
            InitializeComponent();
            var version = Program.AssemblyVersion;
            TitleLabel.Text = string.Format(
                Program.IsAfterUpgrade ? Localisable.NewsPopup_UpdatedTitle : Localisable.NewsPopup_FirstStartTitle,
                version.Major + "." + version.Minor + (version.Build > 0 ? "." + version.Build : string.Empty));

            SettingsUi.BindCheck(NeverShowCheck, x => x.MiscFeedbackNagNeverShow, this);
        }

        public static async Task ShowPopupAsync(Window? owner)
        {
            if (Settings.Default.MiscFeedbackNagNeverShow) return;
            var popup = new NewsPopup();
            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await popup.ShowDialog(owner);
            }
            else
            {
                var tcs = new TaskCompletionSource<bool>();
                popup.Closed += (_, _) => tcs.TrySetResult(true);
                popup.Show();
                await tcs.Task;
            }
        }

        private void OnRootPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            // Clicking anywhere that is not a button closes the popup (same as the original).
            if (e.Source is Button) return;
            Close();
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

        private void OnReleaseNotesClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.GithubReleasesLink);

        private void OnSourceClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.GithubLink);

        private void OnLicenseClick(object? sender, RoutedEventArgs e) => MessageBoxes.DisplayLicense();

        private void OnPrivacyClick(object? sender, RoutedEventArgs e) => MessageBoxes.DisplayPrivacyPolicy();

        private void OnHelpClick(object? sender, RoutedEventArgs e) => MessageBoxes.DisplayHelp();

        private void OnFeedbackClick(object? sender, RoutedEventArgs e) => _ = FeedbackBox.ShowFeedbackBoxAsync(this, false);

        private void OnDonateClick(object? sender, RoutedEventArgs e) =>
            _ = UrlOpener.OpenUrlAsync(this, AppInfo.DonateLink);
    }
}
