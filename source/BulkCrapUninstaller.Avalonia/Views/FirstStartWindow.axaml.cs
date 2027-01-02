using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;

namespace BulkCrapUninstaller.Avalonia.Views
{
    /// <summary>Avalonia port of Forms.Wizards.FirstStartBox (6 page setup wizard).</summary>
    public partial class FirstStartWindow : Window
    {
        private sealed class LanguageItem
        {
            public LanguageItem(CultureInfo culture)
            {
                Culture = culture;
            }

            public CultureInfo Culture { get; }
            public override string ToString() => Culture.DisplayName;
        }

        private readonly Control[] _pages;
        private readonly Settings _settings = Settings.Default;
        private int _pageIndex;

        public FirstStartWindow() : this(true)
        {
        }

        public FirstStartWindow(bool canExit)
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();
            if (!canExit)
            {
                ExitButton.IsEnabled = false;
                ExitButton.IsVisible = false;
            }

            _pages = new Control[] { Page1, Page2, Page3, PageCorrupted, PageNetwork, Page5 };

            SettingsUi.BindCheck(CheckBoxGroups, x => x.UninstallerListUseGroups, this);
            SettingsUi.BindCheck(CheckBoxCheckboxes, x => x.UninstallerListUseCheckboxes, this);
            SettingsUi.BindCheck(CheckBoxCertTest, x => x.AdvancedTestCertificates, this);
            SettingsUi.BindCheck(CheckBoxDisableProtection, x => x.AdvancedDisableProtection, this);
            SettingsUi.BindCheck(CheckBoxListProtected, x => x.FilterShowProtected, this);
            SettingsUi.BindCheck(CheckBoxListSysComp, x => x.FilterShowSystemComponents, this);
            SettingsUi.BindCheck(CheckBoxInvalidTest, x => x.AdvancedTestInvalid, this);
            SettingsUi.BindCheck(CheckBoxOrphans, x => x.AdvancedDisplayOrphans, this);
            SettingsUi.BindCheck(CheckBoxSendStats, x => x.MiscSendStatistics, this);
            SettingsUi.BindCheck(CheckBoxUpdateSearch, x => x.MiscCheckForUpdates, this);
            SettingsUi.BindCheck(CheckBoxRatings, x => x.MiscUserRatings, this);

            var languageItems = new System.Collections.Generic.List<object> { Localisable.DefaultLanguage };
            foreach (var culture in CultureConfigurator.SupportedLanguages.OrderBy(x => x.DisplayName))
                languageItems.Add(new LanguageItem(culture));
            LanguageCombo.ItemsSource = languageItems;
            var selected = languageItems.OfType<LanguageItem>()
                .FirstOrDefault(x => x.Culture.Name.Equals(_settings.Language, StringComparison.OrdinalIgnoreCase));
            LanguageCombo.SelectedItem = (object?)selected ?? Localisable.DefaultLanguage;

            ShowPage(0);
        }

        private void ShowPage(int page)
        {
            _pageIndex = Math.Clamp(page, 0, _pages.Length - 1);
            for (var i = 0; i < _pages.Length; i++)
                _pages[i].IsVisible = i == _pageIndex;

            ProgressText.Text = $"{_pageIndex + 1} / {_pages.Length}";
            PrevButton.IsEnabled = _pageIndex > 0;
            var isLastPage = _pageIndex == _pages.Length - 1;
            NextLabel.Text = isLastPage ? "Finish setup" : "Continue";
            NextGlyph.Text = isLastPage ? "\uE73E" : "\uE72A";
        }

        private async void OnLanguageApplyClick(object? sender, RoutedEventArgs e)
        {
            _settings.Language = LanguageCombo.SelectedItem is LanguageItem item ? item.Culture.Name : string.Empty;
            _settings.Save();
            Program.Restart();
            await Task.CompletedTask;
        }

        private async void OnContactClick(object? sender, RoutedEventArgs e)
        {
            await OpenUrlAsync(AppInfo.ContactUrl);
        }

        private async void OnHomepageClick(object? sender, RoutedEventArgs e)
        {
            await OpenUrlAsync(AppInfo.HomepageUrl);
        }

        private async Task OpenUrlAsync(string url)
        {
            try
            {
                if (!Klocman.Tools.WindowsTools.IsNetworkAvailable())
                {
                    await MessageBoxes.NoNetworkConnectedAsync(this);
                    return;
                }

                if (await MessageBoxes.OpenUrlsMessageBoxAsync(1, this))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        await MessageBoxes.OpenUrlErrorAsync(ex, this);
                    }
                }
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private void OnPrevClick(object? sender, RoutedEventArgs e)
        {
            ShowPage(_pageIndex - 1);
        }

        private void OnNextClick(object? sender, RoutedEventArgs e)
        {
            if (_pageIndex >= _pages.Length - 1)
            {
                FinishWizard();
                return;
            }

            ShowPage(_pageIndex + 1);
        }

        private void OnExitClick(object? sender, RoutedEventArgs e)
        {
            FinishWizard();
        }

        private void FinishWizard()
        {
            try
            {
                _settings.MiscFirstRun = false;
                _settings.Save();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            Close();
        }

        private async void OnMoreClick(object? sender, RoutedEventArgs e)
        {
            await SettingsWindow.ShowDialogAsync(this, SettingsTab.General);
        }

        private void OnHelpClick(object? sender, RoutedEventArgs e)
        {
            MessageBoxes.DisplayHelp();
        }

        protected override void OnClosed(EventArgs e)
        {
            _settings.SettingBinder.RemoveHandlers(this);
            base.OnClosed(e);
        }

        public static async Task ShowAsync(Window? owner, bool canExit)
        {
            var window = new FirstStartWindow(canExit);
            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await window.ShowDialog(owner);
            }
            else
            {
                var tcs = new TaskCompletionSource<bool>();
                window.Closed += (_, _) => tcs.TrySetResult(true);
                window.Show();
                await tcs.Task;
            }
        }
    }
}
