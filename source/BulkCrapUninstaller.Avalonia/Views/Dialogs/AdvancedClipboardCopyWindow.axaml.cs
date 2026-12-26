using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Controls;
using BulkCrapUninstaller.Functions;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    /// <summary>Avalonia port of Forms.Helpers.AdvancedClipboardCopyWindow / Controls.AdvancedClipboardCopy.</summary>
    public partial class AdvancedClipboardCopyWindow : Window
    {
        private IReadOnlyList<ApplicationUninstallerEntry> _targets = Array.Empty<ApplicationUninstallerEntry>();
        private bool _suppress;

        public AdvancedClipboardCopyWindow()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();
            var items = ClipboardCopyItem.Items.ToList();
            InsertCombo.ItemsSource = items;
            InsertCombo.SelectedIndex = 0;
        }

        public string PatternText
        {
            get => PatternBox.Text ?? string.Empty;
            set => PatternBox.Text = value;
        }

        public string Result => ResultsBox.Text ?? string.Empty;

        public static async Task ShowDialogAsync(Window? owner, IEnumerable<ApplicationUninstallerEntry> targets)
        {
            var window = new AdvancedClipboardCopyWindow
            {
                _targets = targets.ToList(),
                PatternText = "{" + nameof(ApplicationUninstallerEntry.DisplayName) + "} - {" + nameof(ApplicationUninstallerEntry.UninstallString) + "}"
            };
            window.RefreshResult();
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

        private void RefreshResult()
        {
            try
            {
                var pattern = UnescapeCheck.IsChecked == true
                    ? Regex.Unescape(PatternBox.Text ?? string.Empty)
                    : PatternBox.Text ?? string.Empty;
                ResultsBox.Text = string.Join(Environment.NewLine,
                    _targets.Select(x => ClipboardCopyItem.GetStringFromPattern(pattern, x)).ToArray());
            }
            catch (Exception ex)
            {
                ResultsBox.Text = ex.Message;
            }
        }

        private void OnPatternChanged(object? sender, TextChangedEventArgs e)
        {
            if (!_suppress) RefreshResult();
        }

        private void OnOptionChanged(object? sender, RoutedEventArgs e)
        {
            if (!_suppress) RefreshResult();
        }

        private void OnInsertChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppress || InsertCombo.SelectedIndex <= 0) return;
            if (InsertCombo.SelectedItem is not ClipboardCopyItem item) return;

            var text = PatternBox.Text ?? string.Empty;
            var start = Math.Clamp(Math.Min(PatternBox.SelectionStart, PatternBox.SelectionEnd), 0, text.Length);
            var end = Math.Clamp(Math.Max(PatternBox.SelectionStart, PatternBox.SelectionEnd), 0, text.Length);
            _suppress = true;
            PatternBox.Text = text.Remove(start, end - start).Insert(start, item.Name);
            PatternBox.CaretIndex = start + item.Name.Length;
            InsertCombo.SelectedIndex = 0;
            _suppress = false;
            RefreshResult();
        }

        private void OnHelpClick(object? sender, RoutedEventArgs e)
        {
            MessageBoxes.DisplayHelp();
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e)
        {
            Close();
        }

        private async void OnCopyClick(object? sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(Result))
            {
                await MessageBoxes.NothingToCopyAsync(this);
                return;
            }

            try
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard != null)
                    await clipboard.SetTextAsync(Result);
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }
    }
}
