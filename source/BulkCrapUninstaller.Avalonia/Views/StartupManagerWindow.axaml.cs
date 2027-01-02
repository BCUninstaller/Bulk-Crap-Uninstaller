using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Startup;
using UninstallTools.Startup.Browser;
using UninstallTools.Startup.Normal;
using UninstallTools.Startup.Service;
using UninstallTools.Startup.Task;
using Bitmap = Avalonia.Media.Imaging.Bitmap;

namespace BulkCrapUninstaller.Avalonia.Views
{
    /// <summary>Avalonia port of UninstallTools.Dialogs.StartupManagerWindow.</summary>
    public partial class StartupManagerWindow : Window
    {
        public sealed class StartupRowVm
        {
            public StartupRowVm(StartupEntryBase entry, Bitmap? icon)
            {
                Entry = entry;
                Icon = icon;
            }

            public StartupEntryBase Entry { get; }
            public Bitmap? Icon { get; }
            public string ProgramName => Entry.ProgramName ?? string.Empty;
            public string Company => Entry.Company ?? string.Empty;
            public string Location => Entry.ParentShortName ?? string.Empty;
            public string Command => Entry.Command ?? string.Empty;
            public bool Enabled => !Entry.Disabled;
            public string EnabledText => (!Entry.Disabled).ToYesNo();
            public IBrush TextBrush => Entry.Disabled ? UiColors.TextTertiaryBrush : UiColors.TextPrimaryBrush;
            public IBrush DetailBrush => Entry.Disabled ? UiColors.TextTertiaryBrush : UiColors.TextSecondaryBrush;
            public IBrush EnabledBrush => Entry.Disabled ? UiColors.TextTertiaryBrush : UiColors.SuccessBrush;
        }

        private List<StartupEntryBase> _allItems = new();
        private List<StartupRowVm> _rows = new();

        public StartupManagerWindow()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();
        }

        /// <summary>All startup items (returned to the main window after the dialog closes).</summary>
        public IEnumerable<StartupEntryBase> AllItems => _allItems;

        private IEnumerable<StartupEntryBase> Selection =>
            (EntriesList.SelectedItems?.OfType<StartupRowVm>() ?? Enumerable.Empty<StartupRowVm>()).Select(x => x.Entry);

        /// <summary>Main window entry point: returns all startup entries after the user closes the dialog.</summary>
        public static async Task<IEnumerable<StartupEntryBase>> ShowManagerDialogAsync(Window? owner)
        {
            var window = new StartupManagerWindow();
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

            return window.AllItems;
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            _ = ReloadItemsAsync();
        }

        private async Task ReloadItemsAsync()
        {
            ExportButton.IsEnabled = false;
            try
            {
                var items = await Task.Run(() => StartupManager.GetAllStartupItems().ToList());
                _allItems = items;
                _rows = items.Select(entry => new StartupRowVm(entry, GetEntryIcon(entry))).ToList();
                UpdateList();
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private static Bitmap? GetEntryIcon(StartupEntryBase entry)
        {
            try
            {
                if (!string.IsNullOrEmpty(entry.CommandFilePath) && File.Exists(entry.CommandFilePath))
                {
                    var ico = System.Drawing.Icon.ExtractAssociatedIcon(entry.CommandFilePath);
                    if (ico != null) return IconService.FromIcon(ico);
                }
            }
            catch
            {
                // icon is optional
            }

            return IconService.GetIconFallback();
        }

        private void UpdateList()
        {
            if (_allItems == null) return;
            var selectedFilter = FilterCombo.SelectedIndex;
            var query = from item in _rows
                        where selectedFilter == 0 ||
                              (selectedFilter == 1 && item.Entry is StartupEntry) ||
                              (selectedFilter == 2 && item.Entry is TaskEntry) ||
                              (selectedFilter == 3 && item.Entry is BrowserHelperEntry) ||
                              (selectedFilter == 4 && item.Entry is ServiceEntry)
                        orderby item.ProgramName ascending
                        select item;
            EntriesList.ItemsSource = query.ToList();
            ExportButton.IsEnabled = false;
        }

        private void OnFilterChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_allItems != null && IsLoaded)
                UpdateList();
        }

        private async void OnRefreshClick(object? sender, RoutedEventArgs e)
        {
            await ReloadItemsAsync();
        }

        private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            ExportButton.IsEnabled = Selection.Any();
        }

        private async Task ShowActionErrorAsync(Exception ex, string context, string? extraInfo = null)
        {
            if (ex is System.Security.SecurityException || ex is UnauthorizedAccessException)
            {
                await MessageBoxes.GenericErrorAsync(this,
                    $"Access denied while {context}." + (string.IsNullOrWhiteSpace(extraInfo) ? "" : $" {extraInfo}") +
                    $"\nError: {ex.Message}\n\n" +
                    "You may not have sufficient permissions to perform this operation. Here are some possible causes:\n" +
                    "1.\tService/File Permissions: The user (even admin) may lack permissions on the specific item. Security descriptors can restrict who can modify or delete a service/file.\n" +
                    "2.\tWMI Namespace Permissions: The user may lack permissions on the root\\CIMV2 namespace.\n" +
                    "3.\tService/File in Use: Some system services cannot be deleted or modified, even by administrators.\n" +
                    "4.\tAnti-malware/AV: Security software may block service modifications.");
            }
            else
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        // ---------------------------------------------------------------------
        // Context menu state
        // ---------------------------------------------------------------------

        private void OnMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            var selection = Selection.ToList();
            MoveToRegistryItem.IsEnabled = false;
            EnabledItem.IsEnabled = false;
            RunForAllUsersItem.IsEnabled = false;
            EnabledItem.IsChecked = false;
            RunForAllUsersItem.IsChecked = false;
            OpenFileLocationItem.IsEnabled = selection.Count > 0;
            OpenLinkLocationItem.IsEnabled = selection.Count > 0;
            RunCommandItem.IsEnabled = selection.Count > 0;
            CopyItem.IsEnabled = selection.Count > 0;
            BackupItem.IsEnabled = selection.Count > 0;
            DeleteItem.IsEnabled = selection.Count > 0;

            foreach (var item in selection.OfType<StartupEntry>())
            {
                if (!item.IsRegKey)
                {
                    MoveToRegistryItem.IsEnabled = true;
                    break;
                }
            }

            if (selection.Count == 0) return;

            // Tri-state checkboxes (null = mixed selection), same as the original context menu.
            var enabledValues = selection.Select(x => !x.Disabled).Distinct().ToList();
            EnabledItem.IsEnabled = true;
            // Mixed selections are shown as unchecked (same as the original tri-state fallback) and clicking checks them.
            EnabledItem.IsChecked = enabledValues.Count == 1 && enabledValues[0];

            var normalEntries = selection.OfType<StartupEntry>().ToList();
            if (normalEntries.Count > 0)
            {
                var allUsersValues = normalEntries.Select(x => x.AllUsers).Distinct().ToList();
                RunForAllUsersItem.IsEnabled = true;
                RunForAllUsersItem.IsChecked = allUsersValues.Count == 1 && allUsersValues[0];
                MoveToRegistryItem.IsEnabled = normalEntries.Any(x => !x.IsRegKey);
            }
        }

        // ---------------------------------------------------------------------
        // Actions
        // ---------------------------------------------------------------------

        private async void OnToggleEnabledClick(object? sender, RoutedEventArgs e)
        {
            var enable = EnabledItem.IsChecked == true;
            var selection = Selection.ToList();
            if (selection.Count == 0) return;
            foreach (var item in selection)
            {
                try
                {
                    item.Disabled = !enable;
                }
                catch (Exception ex)
                {
                    await ShowActionErrorAsync(ex, "enabling/disabling entry", $"Entry: {item.ProgramName}");
                }
            }

            RefreshRowStates();
            UpdateList();
        }

        private async void OnToggleAllUsersClick(object? sender, RoutedEventArgs e)
        {
            var allUsers = RunForAllUsersItem.IsChecked == true;
            var selection = Selection.ToList();
            foreach (var item in selection.OfType<StartupEntry>())
            {
                try
                {
                    item.AllUsers = allUsers;
                }
                catch (Exception ex)
                {
                    await ShowActionErrorAsync(ex, "setting run for all users", $"Entry: {item.ProgramName}");
                }
            }

            RefreshRowStates();
            UpdateList();
        }

        private void RefreshRowStates()
        {
            // Recreate row view models so text brushes/labels reflect new state.
            _rows = _allItems.Select(entry =>
            {
                var old = _rows.FirstOrDefault(x => ReferenceEquals(x.Entry, entry));
                return new StartupRowVm(entry, old?.Icon ?? GetEntryIcon(entry));
            }).ToList();
        }

        private async void OnMoveToRegistryClick(object? sender, RoutedEventArgs e)
        {
            foreach (var item in Selection.OfType<StartupEntry>().ToList())
            {
                try
                {
                    StartupEntryManager.MoveToRegistry(item);
                }
                catch (Exception ex)
                {
                    await ShowActionErrorAsync(ex, "moving to registry", $"Entry: {item.ProgramName}");
                }
            }

            await ReloadItemsAsync();
        }

        private async void OnOpenFileLocationClick(object? sender, RoutedEventArgs e)
        {
            foreach (var item in Selection.ToList())
            {
                try
                {
                    if (item.CommandFilePath == null)
                        throw new IOException("Invalid path" + "\n" + item.Command);
                    WindowsTools.OpenExplorerFocusedOnObject(item.CommandFilePath);
                }
                catch (Exception ex)
                {
                    await ShowActionErrorAsync(ex, "opening file location", $"Path: {item.CommandFilePath}");
                }
            }
        }

        private async void OnOpenLinkLocationClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                StartupManager.OpenStartupEntryLocations(Selection.ToList());
            }
            catch (Exception ex)
            {
                await ShowActionErrorAsync(ex, "opening link location");
            }
        }

        private async void OnRunCommandClick(object? sender, RoutedEventArgs e)
        {
            foreach (var item in Selection.ToList())
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(item.Command) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    await ShowActionErrorAsync(ex, "running command", $"Command: {item.Command}");
                    break;
                }
            }
        }

        private async void OnCopyClick(object? sender, RoutedEventArgs e)
        {
            var parts = Selection.Select(x => x.ToLongString()).ToArray();
            if (!parts.Any()) return;
            try
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard != null)
                    await clipboard.SetTextAsync(string.Join(Environment.NewLine, parts));
            }
            catch (Exception ex)
            {
                await ShowActionErrorAsync(ex, "copying to clipboard");
            }
        }

        private async void OnBackupClick(object? sender, RoutedEventArgs e)
        {
            var path = await MessageBoxes.SelectFolderAsync("Select backup directory", this);
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            foreach (var item in Selection.ToList())
            {
                try
                {
                    item.CreateBackup(path);
                }
                catch (Exception ex)
                {
                    await ShowActionErrorAsync(ex, "creating backup", $"Entry: {item.ProgramName}");
                }
            }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                await ShowActionErrorAsync(ex, "opening backup folder", $"Path: {path}");
            }

            RefreshRowStates();
            UpdateList();
        }

        private async void OnDeleteClick(object? sender, RoutedEventArgs e)
        {
            var selection = Selection.ToList();
            if (selection.Count == 0) return;
            var result = await CustomMessageBox.ShowDialogAsync(this,
                new MsgBoxSettings("Delete startup entries", "Delete the selected startup entries?",
                    "This action cannot be undone. Create a backup first if you might need to restore them.",
                    MsgIcon.Question, "Delete", "Cancel"));
            if (result != PressedButton.Middle) return;

            foreach (var item in selection)
            {
                try
                {
                    item.Delete();
                }
                catch (Exception ex)
                {
                    await ShowActionErrorAsync(ex, "deleting startup entry", $"Entry: {item.ProgramName}");
                }
            }

            await ReloadItemsAsync();
        }

        private async void OnEntriesDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (EntriesList.SelectedItems?.Count > 0)
                OnOpenFileLocationClick(sender, new RoutedEventArgs());
        }

        private void OnEntriesKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Delete && Selection.Any())
            {
                OnDeleteClick(sender, new RoutedEventArgs());
                e.Handled = true;
            }
        }

        private async void OnExportClick(object? sender, RoutedEventArgs e)
        {
            var parts = Selection.Select(x => x.ToLongString()).ToArray();
            if (!parts.Any()) return;
            try
            {
                var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (storage == null) return;
                var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export startup entries",
                    SuggestedFileName = "StartupEntries.txt",
                    DefaultExtension = "txt",
                    FileTypeChoices = new[] { new FilePickerFileType("Text file") { Patterns = new[] { "*.txt" } }, FilePickerFileTypes.All }
                });
                var path = file?.TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) return;
                File.WriteAllText(path, string.Join(Environment.NewLine, parts));
            }
            catch (Exception ex)
            {
                await ShowActionErrorAsync(ex, "saving file");
            }
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
