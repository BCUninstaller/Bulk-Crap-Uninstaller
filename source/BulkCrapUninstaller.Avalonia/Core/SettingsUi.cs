using System;
using System.Linq.Expressions;
using Avalonia.Controls;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Klocman.Tools;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>
    ///     Small binding helpers replacing the WinForms SettingBinder.BindControl extension methods.
    /// </summary>
    internal static class SettingsUi
    {
        private static readonly SettingBinder<Settings> Binder = Settings.Default.SettingBinder;

        public static void BindCheck(CheckBox box, Expression<Func<Settings, bool>> setting, object tag)
        {
            var property = ReflectionTools.GetPropertyInfo(setting);
            var settings = Settings.Default;
            var suppress = false;

            box.IsChecked = (bool)property.GetValue(settings, null);

            box.IsCheckedChanged += (_, _) =>
            {
                if (suppress) return;
                var value = box.IsChecked == true;
                if ((bool)property.GetValue(settings, null) != value)
                    property.SetValue(settings, value, null);
            };

            Binder.Subscribe((_, args) =>
            {
                if (box.IsChecked == args.NewValue) return;
                suppress = true;
                box.IsChecked = args.NewValue;
                suppress = false;
            }, setting, tag);
        }

        public static void BindCheckReverse(CheckBox box, Expression<Func<Settings, bool>> setting, object tag)
        {
            var property = ReflectionTools.GetPropertyInfo(setting);
            var settings = Settings.Default;
            var suppress = false;

            box.IsChecked = !(bool)property.GetValue(settings, null);

            box.IsCheckedChanged += (_, _) =>
            {
                if (suppress) return;
                var value = box.IsChecked != true;
                if ((bool)property.GetValue(settings, null) != value)
                    property.SetValue(settings, value, null);
            };

            Binder.Subscribe((_, args) =>
            {
                if (box.IsChecked == !args.NewValue) return;
                suppress = true;
                box.IsChecked = !args.NewValue;
                suppress = false;
            }, setting, tag);
        }
    }
}
