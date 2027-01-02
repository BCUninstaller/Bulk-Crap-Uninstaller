using System;
using Avalonia.Controls;
using Avalonia.Media;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.IO;

namespace BulkCrapUninstaller.Avalonia.Controls
{
    /// <summary>Avalonia port of Controls.Settings.UninstallationSettings.</summary>
    public partial class UninstallationSettingsControl : UserControl
    {
        private static readonly IBrush WarningBrush = new SolidColorBrush(Color.Parse("#FF8A4C"));
        private bool _suppress;

        public UninstallationSettingsControl()
        {
            InitializeComponent();
            BindControls();
        }

        /// <summary>Unsubscribes this control from the settings binder (call when hosting window closes).</summary>
        public void Detach()
        {
            Settings.Default.SettingBinder.RemoveHandlers(this);
        }

        private void BindControls()
        {
            var settings = Settings.Default;

            if (Environment.OSVersion.Version < new Version(6, 0))
                CheckBoxShutdown.IsEnabled = false;
            else
                SettingsUi.BindCheck(CheckBoxShutdown, x => x.UninstallPreventShutdown, this);

            CheckBoxRestorePoint.IsEnabled = SysRestore.SysRestoreAvailable();
            _suppress = true;
            CheckBoxRestorePoint.IsChecked = settings.MessagesRestorePoints != YesNoAsk.No;
            _suppress = false;
            CheckBoxRestorePoint.IsCheckedChanged += (_, _) =>
            {
                if (_suppress) return;
                if (CheckBoxRestorePoint.IsChecked == true)
                {
                    if (settings.MessagesRestorePoints == YesNoAsk.No)
                        settings.MessagesRestorePoints = YesNoAsk.Ask;
                }
                else
                {
                    settings.MessagesRestorePoints = YesNoAsk.No;
                }
            };
            settings.SettingBinder.Subscribe((_, args) =>
            {
                _suppress = true;
                CheckBoxRestorePoint.IsChecked = args.NewValue != YesNoAsk.No;
                _suppress = false;
            }, x => x.MessagesRestorePoints, this);

            SettingsUi.BindCheck(CheckBoxConcurrent, x => x.UninstallConcurrency, this);
            SettingsUi.BindCheck(CheckBoxConcurrentOneLoud, x => x.UninstallConcurrentOneLoud, this);
            SettingsUi.BindCheck(CheckBoxManualNoCollisionProtection, x => x.UninstallConcurrentDisableManualCollisionProtection, this);
            SettingsUi.BindCheck(CheckBoxBatchSortQuiet, x => x.AdvancedIntelligentUninstallerSorting, this);
            SettingsUi.BindCheck(CheckBoxDiisableProtection, x => x.AdvancedDisableProtection, this);
            SettingsUi.BindCheck(CheckBoxSimulate, x => x.AdvancedSimulate, this);
            SettingsUi.BindCheck(CheckBoxAutoKillQuiet, x => x.QuietAutoKillStuck, this);
            SettingsUi.BindCheck(CheckBoxRetryQuiet, x => x.QuietRetryFailedOnce, this);
            SettingsUi.BindCheck(CheckBoxGenerate, x => x.QuietAutomatization, this);
            SettingsUi.BindCheck(CheckBoxGenerateStuck, x => x.QuietAutomatizationKillStuck, this);
            SettingsUi.BindCheck(CheckBoxAutoDaemon, x => x.QuietUseDaemon, this);

            // Dependent states
            void UpdateDependentStates()
            {
                CheckBoxGenerateStuck.IsEnabled = settings.QuietAutomatization;
                CheckBoxSimulate.Foreground = settings.AdvancedSimulate ? WarningBrush : UiColors.TextPrimaryBrush;
            }

            settings.SettingBinder.Subscribe((_, _) => UpdateDependentStates(), x => x.QuietAutomatization, this);
            settings.SettingBinder.Subscribe((_, _) => UpdateDependentStates(), x => x.AdvancedSimulate, this);
            UpdateDependentStates();

            // Numeric max concurrency
            _suppress = true;
            MaxConcurrentBox.Value = Math.Clamp(settings.UninstallConcurrentMaxCount, 1, 16);
            _suppress = false;
            MaxConcurrentBox.ValueChanged += (_, _) =>
            {
                if (_suppress) return;
                if (MaxConcurrentBox.Value.HasValue)
                    settings.UninstallConcurrentMaxCount = (int)Math.Clamp(MaxConcurrentBox.Value.Value, 1, 16);
            };
            settings.SettingBinder.Subscribe((_, args) =>
            {
                _suppress = true;
                MaxConcurrentBox.Value = Math.Clamp(args.NewValue, 1, 16);
                _suppress = false;
            }, x => x.UninstallConcurrentMaxCount, this);
        }
    }
}
