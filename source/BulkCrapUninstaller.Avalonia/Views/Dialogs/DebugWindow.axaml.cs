using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.Tracking;
using BulkCrapUninstaller.Properties;
using Klocman.IO;
using Klocman.Tools;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    /// <summary>Avalonia port of Forms.Helpers.DebugWindow (developer/testing helpers).</summary>
    public partial class DebugWindow : Window
    {
        private sealed class MethodItem
        {
            public MethodItem(MethodInfo method)
            {
                Method = method;
            }

            public MethodInfo Method { get; }
            public override string ToString()
            {
                var name = Method.ToString() ?? Method.Name;
                var index = name.IndexOf(' ');
                return index >= 0 ? name.Substring(index + 1) : name;
            }
        }

        private readonly Settings _settings = Settings.Default;

        public DebugWindow()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();

            SettingsUi.BindCheck(FilterHideMicrosoftCheck, x => x.FilterHideMicrosoft, this);
            SettingsUi.BindCheck(DebugCheck, x => x.Debug, this);
            DebugCheck.IsChecked = Program.EnableDebug && _settings.Debug;

            IsInstalledCheck.IsChecked = Program.IsInstalled;
            IsInstalledCheck.IsCheckedChanged += (_, _) => Program.IsInstalled = IsInstalledCheck.IsChecked == true;

            SysRestoreCheck.IsChecked = SysRestore.SysRestoreAvailable();
            StateInfoText.Text = $"Version: {Program.AssemblyVersion}  |  Is64Bit process: {ProcessTools.Is64BitProcess}  |  Network: {WindowsTools.IsNetworkAvailable()}  |  Installed: {Program.IsInstalled}";

            var methods = typeof(MessageBoxes)
                .GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Where(x => x.DeclaringType == typeof(MessageBoxes))
                .OrderBy(x => x.Name)
                .Select(x => new MethodItem(x))
                .ToList();
            MessageMethodCombo.ItemsSource = methods;
            if (methods.Count > 0) MessageMethodCombo.SelectedIndex = 0;
        }

        protected override void OnClosed(EventArgs e)
        {
            _settings.SettingBinder.RemoveHandlers(this);
            base.OnClosed(e);
        }

        private async void OnSendSettingUpdatesClick(object? sender, RoutedEventArgs e)
        {
            _settings.SettingBinder.SendUpdates();
            await Task.CompletedTask;
        }

        private async void OnFinishUsageClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                UsageManager.FinishCollectingData();
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private async void OnSendUsageClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                UsageManager.SendUsageData();
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private async void OnOpenSettingsClick(object? sender, RoutedEventArgs e)
        {
            await SettingsWindow.ShowDialogAsync(this);
        }

        private void OnRestartClick(object? sender, RoutedEventArgs e)
        {
            Program.Restart();
        }

        private async void OnGoMessagesClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (MessageMethodCombo.SelectedItem is not MethodItem item) return;
                var methodInfo = item.Method;
                var parameters = methodInfo.GetParameters();
                object?[] args;
                if (parameters.Length == 0)
                {
                    args = Array.Empty<object?>();
                }
                else
                {
                    var first = parameters[0];
                    if (first.ParameterType == typeof(string[]))
                    {
                        var lines = (MessageTextBox.Text ?? string.Empty)
                            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                        args = new object?[] { lines };
                    }
                    else if (first.ParameterType == typeof(int))
                        args = new object?[] { (int)(MessageNumberBox.Value ?? 0) };
                    else if (first.ParameterType == typeof(Window))
                        args = new object?[] { this };
                    else if (first.ParameterType == typeof(Exception))
                        args = new object?[] { new Exception(MessageTextBox.Text ?? string.Empty) };
                    else if (first.HasDefaultValue && string.IsNullOrEmpty(MessageTextBox.Text))
                        args = parameters.Select(x => x.HasDefaultValue ? x.DefaultValue : null).ToArray();
                    else
                        args = new object?[] { MessageTextBox.Text ?? string.Empty };

                    // Fill remaining optional parameters (e.g. owner window) with defaults.
                    if (parameters.Length > args.Length)
                    {
                        var full = new object?[parameters.Length];
                        Array.Copy(args, full, args.Length);
                        for (var i = args.Length; i < parameters.Length; i++)
                            full[i] = parameters[i].HasDefaultValue ? parameters[i].DefaultValue : null;
                        args = full;
                    }
                }

                var result = methodInfo.Invoke(null, args);
                if (result is Task task)
                    await task;
            }
            catch (Exception exception)
            {
                await MessageBoxes.GenericErrorAsync(this, exception);
            }
        }

        private void OnCrashBackgroundClick(object? sender, RoutedEventArgs e)
        {
            NBug.Settings.ReleaseMode = false;
            new Thread(() => throw new ArgumentException("TestCrashBackgroundThread", new IOException("Inner exception"))).Start();
        }

        private void OnCrashUiClick(object? sender, RoutedEventArgs e)
        {
            NBug.Settings.ReleaseMode = false;
            throw new ArgumentException("TestCrashUiThread", new IOException("Inner exception"));
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
