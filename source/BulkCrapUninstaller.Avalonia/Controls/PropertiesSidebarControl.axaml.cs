using Avalonia.Controls;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Properties;

namespace BulkCrapUninstaller.Avalonia.Controls
{
    /// <summary>
    ///     Avalonia port of Controls.Settings.PropertiesSidebar. Checkboxes are bound to the same settings through
    ///     SettingBinder subscriptions; availability flags show/hide filters that have no matching entries.
    /// </summary>
    public partial class PropertiesSidebarControl : UserControl
    {
        public PropertiesSidebarControl()
        {
            InitializeComponent();
            BindControls();
        }

        private void BindControls()
        {
            SettingsUi.BindCheck(CheckBoxViewCheckboxes, x => x.UninstallerListUseCheckboxes, this);
            SettingsUi.BindCheck(CheckBoxViewGroups, x => x.UninstallerListUseGroups, this);
            SettingsUi.BindCheck(CheckBoxListHideMicrosoft, x => x.FilterHideMicrosoft, this);
            SettingsUi.BindCheck(CheckBoxShowUpdates, x => x.FilterShowUpdates, this);
            SettingsUi.BindCheck(CheckBoxListSysComp, x => x.FilterShowSystemComponents, this);
            SettingsUi.BindCheck(CheckBoxListProtected, x => x.FilterShowProtected, this);
            SettingsUi.BindCheck(CheckBoxShowStoreApps, x => x.FilterShowStoreApps, this);
            SettingsUi.BindCheck(CheckBoxWinFeature, x => x.FilterShowWinFeatures, this);
            SettingsUi.BindCheck(CheckBoxTweaks, x => x.FilterShowTweaks, this);
            SettingsUi.BindCheck(CheckBoxInvalidTest, x => x.AdvancedTestInvalid, this);
            SettingsUi.BindCheck(CheckBoxCertTest, x => x.AdvancedTestCertificates, this);
            SettingsUi.BindCheck(CheckBoxOrphans, x => x.AdvancedDisplayOrphans, this);
            SettingsUi.BindCheck(CheckBoxHighlightSpecial, x => x.AdvancedHighlightSpecial, this);
        }

        /// <summary>Unsubscribes this control from the settings binder (call when hosting window closes).</summary>
        public void Detach()
        {
            Settings.Default.SettingBinder.RemoveHandlers(this);
        }

        public bool SysCompEnabled
        {
            get => CheckBoxListSysComp.IsVisible;
            set { CheckBoxListSysComp.IsEnabled = value; CheckBoxListSysComp.IsVisible = value; }
        }

        public bool ProtectedEnabled
        {
            get => CheckBoxListProtected.IsVisible;
            set { CheckBoxListProtected.IsEnabled = value; CheckBoxListProtected.IsVisible = value; }
        }

        public bool UpdatesEnabled
        {
            get => CheckBoxShowUpdates.IsVisible;
            set { CheckBoxShowUpdates.IsEnabled = value; CheckBoxShowUpdates.IsVisible = value; }
        }

        public bool OrphansEnabled
        {
            get => CheckBoxOrphans.IsVisible;
            set { CheckBoxOrphans.IsEnabled = value; CheckBoxOrphans.IsVisible = value; }
        }

        public bool StoreAppsEnabled
        {
            get => CheckBoxShowStoreApps.IsVisible;
            set { CheckBoxShowStoreApps.IsEnabled = value; CheckBoxShowStoreApps.IsVisible = value; }
        }

        public bool InvalidEnabled
        {
            get => CheckBoxInvalidTest.IsVisible;
            set { CheckBoxInvalidTest.IsEnabled = value; CheckBoxInvalidTest.IsVisible = value; }
        }

        public bool WinFeaturesEnabled
        {
            get => CheckBoxWinFeature.IsVisible;
            set { CheckBoxWinFeature.IsEnabled = value; CheckBoxWinFeature.IsVisible = value; }
        }

        public bool ShowTweaksEnabled
        {
            get => CheckBoxTweaks.IsVisible;
            set { CheckBoxTweaks.IsEnabled = value; CheckBoxTweaks.IsVisible = value; }
        }
    }
}
