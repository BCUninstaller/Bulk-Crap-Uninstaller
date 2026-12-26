using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.Localising;

namespace BulkCrapUninstaller.Avalonia.Views
{
    public enum SettingsTab
    {
        General = 0,
        Interface = 1,
        Uninstallation = 2,
        Detection = 3,
        ExternalTools = 4,
        Folders = 5,
        Miscellaneous = 6
    }

    /// <summary>Avalonia port of Forms.Windows.SettingsWindow (all settings and behaviors preserved).</summary>
    public partial class SettingsWindow : Window
    {
        private sealed class Option<T>
        {
            public Option(T value, string display)
            {
                Value = value;
                Display = display;
            }

            public T Value { get; }
            public string Display { get; }

            public override string ToString() => Display;
        }

        private readonly Settings _settings = Settings.Default;
        private readonly Option<YesNoAsk>[] _yesNoAskOptions;
        private readonly Option<UninstallerListDoubleClickAction>[] _doubleClickOptions;
        private readonly List<object> _languageItems = new();
        private bool _restartNeeded;
        private bool _loading = true;

        public SettingsWindow()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();

            _yesNoAskOptions = Enum.GetValues(typeof(YesNoAsk)).Cast<YesNoAsk>()
                .Select(x => new Option<YesNoAsk>(x, x.GetLocalisedName())).ToArray();
            _doubleClickOptions = Enum.GetValues(typeof(UninstallerListDoubleClickAction)).Cast<UninstallerListDoubleClickAction>()
                .Select(x => new Option<UninstallerListDoubleClickAction>(x, x.GetLocalisedName())).ToArray();

            JunkCombo.ItemsSource = _yesNoAskOptions;
            RestoreCombo.ItemsSource = _yesNoAskOptions;
            DoubleClickCombo.ItemsSource = _doubleClickOptions;

            SetupLanguageCombo();
            BindGeneralTab();
            BindInterfaceTab();
            BindDetectionTab();
            BindExternalTab();
            BindFoldersTab();
            BindMiscTab();
            LoadValues();

            _loading = false;
            _restartNeeded = false;
        }

        private void BindGeneralTab()
        {
            // PropertiesSidebarControl binds itself to the same settings.
        }

        private void SetupLanguageCombo()
        {
            _languageItems.Add(Localisable.DefaultLanguage);
            foreach (var culture in CultureConfigurator.SupportedLanguages.OrderBy(x => x.DisplayName))
                _languageItems.Add(new CultureOption(culture));
            LanguageCombo.ItemsSource = _languageItems;
        }

        private sealed class CultureOption
        {
            public CultureOption(CultureInfo culture)
            {
                Culture = culture;
            }

            public CultureInfo Culture { get; }
            public override string ToString() => Culture.DisplayName;
        }

        private void LoadValues()
        {
            // Language
            var language = _settings.Language;
            var selectedLanguage = _languageItems.OfType<CultureOption>()
                .FirstOrDefault(x => x.Culture.Name.Equals(language, StringComparison.OrdinalIgnoreCase));
            LanguageCombo.SelectedItem = (object?)selectedLanguage ?? Localisable.DefaultLanguage;

            // Interface combos
            JunkCombo.SelectedItem = _yesNoAskOptions.FirstOrDefault(x => x.Value == _settings.MessagesRemoveJunk);
            RestoreCombo.SelectedItem = _yesNoAskOptions.FirstOrDefault(x => x.Value == _settings.MessagesRestorePoints);
            DoubleClickCombo.SelectedItem = _doubleClickOptions.FirstOrDefault(x => x.Value == _settings.UninstallerListDoubleClickAction);

            // Backup radio
            UpdateBackupRadiosFromSetting();
            BackupDirectoryBox.Text = _settings.BackupLeftoversDirectory ?? string.Empty;
            UpdateBackupControlsEnabled();

            // External commands
            ExternalContent.IsEnabled = _settings.ExternalEnable;
            PreUninstallBox.Text = _settings.ExternalPreCommands ?? string.Empty;
            PostUninstallBox.Text = _settings.ExternalPostCommands ?? string.Empty;

            // Folders
            ProgramFoldersBox.Text = _settings.FoldersCustomProgramDirs ?? string.Empty;
            CheckBoxRemovable.IsEnabled = _settings.FoldersAutoDetect;
        }

        private void BindInterfaceTab()
        {
            SettingsUi.BindCheck(CheckBoxColorblind, x => x.MiscColorblind, this);
            SettingsUi.BindCheck(CheckBoxDpiaware, x => x.WindowDpiAware, this);
            SettingsUi.BindCheck(CheckBoxLoud, x => x.MessagesAskRemoveLoudItems, this);
            SettingsUi.BindCheck(CheckBoxShowAllBadJunk, x => x.MessagesShowAllBadJunk, this);
            SettingsUi.BindCheck(CheckBoxNeverFeedback, x => x.MiscFeedbackNagNeverShow, this);

            _settings.SettingBinder.Subscribe((_, args) =>
            {
                var newSelection = _yesNoAskOptions.FirstOrDefault(x => x.Value == args.NewValue);
                if (newSelection != null && !ReferenceEquals(JunkCombo.SelectedItem, newSelection))
                    JunkCombo.SelectedItem = newSelection;
            }, x => x.MessagesRemoveJunk, this);

            _settings.SettingBinder.Subscribe((_, args) =>
            {
                var newSelection = _yesNoAskOptions.FirstOrDefault(x => x.Value == args.NewValue);
                if (newSelection != null && !ReferenceEquals(RestoreCombo.SelectedItem, newSelection))
                    RestoreCombo.SelectedItem = newSelection;
            }, x => x.MessagesRestorePoints, this);

            _settings.SettingBinder.Subscribe((_, args) =>
            {
                var newSelection = _doubleClickOptions.FirstOrDefault(x => x.Value == args.NewValue);
                if (newSelection != null && !ReferenceEquals(DoubleClickCombo.SelectedItem, newSelection))
                    DoubleClickCombo.SelectedItem = newSelection;
            }, x => x.UninstallerListDoubleClickAction, this);

            _settings.SettingBinder.Subscribe((_, _) => UpdateBackupRadiosFromSetting(), x => x.BackupLeftovers, this);
            _settings.SettingBinder.Subscribe((_, args) =>
            {
                if (BackupDirectoryBox.Text != (args.NewValue ?? string.Empty))
                    BackupDirectoryBox.Text = args.NewValue ?? string.Empty;
            }, x => x.BackupLeftoversDirectory, this);
        }

        private void BindDetectionTab()
        {
            SettingsUi.BindCheck(CheckBoxScanRegistry, x => x.ScanRegistry, this);
            SettingsUi.BindCheck(CheckBoxScanDrives, x => x.ScanDrives, this);
            SettingsUi.BindCheck(CheckBoxPreDefined, x => x.ScanPreDefined, this);
            SettingsUi.BindCheck(CheckBoxChoco, x => x.ScanChocolatey, this);
            SettingsUi.BindCheck(CheckBoxScoop, x => x.ScanScoop, this);
            SettingsUi.BindCheck(CheckBoxOculus, x => x.ScanOculus, this);
            SettingsUi.BindCheck(CheckBoxScanSteam, x => x.ScanSteam, this);
            SettingsUi.BindCheck(CheckBoxScanStoreApps, x => x.ScanStoreApps, this);
            SettingsUi.BindCheck(CheckBoxScanWinFeatures, x => x.ScanWinFeatures, this);
            SettingsUi.BindCheck(CheckBoxScanWinUpdates, x => x.ScanWinUpdates, this);
        }

        private void BindExternalTab()
        {
            SettingsUi.BindCheck(CheckBoxEnableExternal, x => x.ExternalEnable, this);
            CheckBoxEnableExternal.IsCheckedChanged += (_, _) => ExternalContent.IsEnabled = CheckBoxEnableExternal.IsChecked == true;
            PreUninstallBox.LostFocus += (_, _) => SaveExternalCommands();
            PostUninstallBox.LostFocus += (_, _) => SaveExternalCommands();
        }

        private void BindFoldersTab()
        {
            SettingsUi.BindCheck(CheckBoxAutoDetectFolders, x => x.FoldersAutoDetect, this);
            SettingsUi.BindCheck(CheckBoxRemovable, x => x.FoldersScanRemovable, this);
            CheckBoxAutoDetectFolders.IsCheckedChanged += (_, _) =>
                CheckBoxRemovable.IsEnabled = CheckBoxAutoDetectFolders.IsChecked == true;
            ProgramFoldersBox.LostFocus += (_, _) => _settings.FoldersCustomProgramDirs = ProgramFoldersBox.Text ?? string.Empty;
        }

        private void BindMiscTab()
        {
            SettingsUi.BindCheck(CheckBoxCacheCerts, x => x.CacheCertificates, this);
            SettingsUi.BindCheck(CheckBoxCacheInfo, x => x.CacheAppInfo, this);
            SettingsUi.BindCheck(CheckBoxAutoLoad, x => x.MiscAutoLoadDefaultList, this);
            SettingsUi.BindCheck(CheckBoxUpdateSearch, x => x.MiscCheckForUpdates, this);
            SettingsUi.BindCheck(CheckBoxSendStats, x => x.MiscSendStatistics, this);
            SettingsUi.BindCheck(CheckBoxRatings, x => x.MiscUserRatings, this);
        }

        private void SaveExternalCommands()
        {
            _settings.ExternalPreCommands = PreUninstallBox.Text ?? string.Empty;
            _settings.ExternalPostCommands = PostUninstallBox.Text ?? string.Empty;
        }

        private void UpdateBackupRadiosFromSetting()
        {
            var previous = _loading;
            _loading = true;
            switch (_settings.BackupLeftovers)
            {
                case YesNoAsk.Ask:
                    RadioBackupAsk.IsChecked = true;
                    break;
                case YesNoAsk.Yes:
                    RadioBackupAuto.IsChecked = true;
                    break;
                case YesNoAsk.No:
                    RadioBackupNever.IsChecked = true;
                    break;
            }

            _loading = previous;
            UpdateBackupControlsEnabled();
        }

        private void UpdateBackupControlsEnabled()
        {
            var auto = RadioBackupAuto.IsChecked == true;
            BackupDirectoryBox.IsEnabled = auto;
            BackupBrowseButton.IsEnabled = auto;
        }

        public SettingsTab OpenedTab
        {
            get => (SettingsTab)Math.Clamp(Tabs.SelectedIndex, 0, 6);
            set => Tabs.SelectedIndex = (int)value;
        }

        // ---------------------------------------------------------------
        // Event handlers
        // ---------------------------------------------------------------

        private void OnLanguageChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (LanguageCombo.SelectedItem is CultureOption option)
            {
                _settings.Language = option.Culture.Name;
            }
            else if (LanguageCombo.SelectedItem is string)
            {
                _settings.Language = string.Empty;
            }

            _restartNeeded = true;
            RestartHint.Text = "The application will have to be restarted for the language change to take effect.";
        }

        private void OnDoubleClickChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (DoubleClickCombo.SelectedItem is Option<UninstallerListDoubleClickAction> option)
                _settings.UninstallerListDoubleClickAction = option.Value;
        }

        private void OnJunkComboChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (JunkCombo.SelectedItem is Option<YesNoAsk> option)
                _settings.MessagesRemoveJunk = option.Value;
        }

        private void OnRestoreComboChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            if (RestoreCombo.SelectedItem is Option<YesNoAsk> option)
                _settings.MessagesRestorePoints = option.Value;
        }

        private void OnBackupRadioChanged(object? sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (RadioBackupAsk.IsChecked == true)
                _settings.BackupLeftovers = YesNoAsk.Ask;
            else if (RadioBackupAuto.IsChecked == true)
                _settings.BackupLeftovers = YesNoAsk.Yes;
            else if (RadioBackupNever.IsChecked == true)
                _settings.BackupLeftovers = YesNoAsk.No;
            UpdateBackupControlsEnabled();
        }

        private void OnBackupDirLostFocus(object? sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.BackupLeftoversDirectory = BackupDirectoryBox.Text ?? string.Empty;
        }

        private async void OnBackupBrowseClick(object? sender, RoutedEventArgs e)
        {
            var path = await MessageBoxes.SelectFolderAsync("Select backup directory", this);
            if (string.IsNullOrEmpty(path)) return;
            BackupDirectoryBox.Text = path;
            _settings.BackupLeftoversDirectory = path;
        }

        private void OnExternalEnableChanged(object? sender, RoutedEventArgs e)
        {
            if (_loading) return;
            ExternalContent.IsEnabled = CheckBoxEnableExternal.IsChecked == true;
        }

        private void OnClearCachesClick(object? sender, RoutedEventArgs e)
        {
            Program.ClearCaches(true);
            ClearCachesButton.IsEnabled = false;
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e)
        {
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            // Persist text inputs and remove setting handlers registered through SettingUi / SettingBinder.
            if (!_loading)
            {
                SaveExternalCommands();
                _settings.FoldersCustomProgramDirs = ProgramFoldersBox.Text ?? string.Empty;
                if (RadioBackupAuto.IsChecked == true)
                    _settings.BackupLeftoversDirectory = BackupDirectoryBox.Text ?? string.Empty;
            }

            GeneralSidebar.Detach();
            UninstallationSettings.Detach();
            _settings.SettingBinder.RemoveHandlers(this);
            _settings.Save();

            if (_restartNeeded)
            {
                var restart = _restartNeeded;
                _restartNeeded = false;
                _ = AskRestartAsync(restart);
            }

            base.OnClosed(e);
        }

        private static async Task AskRestartAsync(bool restart)
        {
            if (restart && await MessageBoxes.RestartNeededForSettingChangeQuestionAsync(WindowHelper.GetActiveWindow()))
                Program.Restart();
        }

        public static async Task ShowDialogAsync(Window? owner, SettingsTab tab = SettingsTab.General)
        {
            var window = new SettingsWindow { OpenedTab = tab };
            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible && owner is not SettingsWindow)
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
