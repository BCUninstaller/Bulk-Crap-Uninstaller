using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.Localising;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstaller.Avalonia.Views
{
    /// <summary>Avalonia port of Forms.Windows.JunkRemoveWindow.</summary>
    public partial class JunkRemoveWindow : Window
    {
        public sealed class JunkRowVm : INotifyPropertyChanged
        {
            private readonly Action _onCheckedChanged;
            private bool _isChecked;

            public JunkRowVm(IJunkResult item, Action onCheckedChanged)
            {
                Item = item;
                _onCheckedChanged = onCheckedChanged;
            }

            public IJunkResult Item { get; }

            public bool IsChecked
            {
                get => _isChecked;
                set
                {
                    if (_isChecked == value) return;
                    _isChecked = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
                    _onCheckedChanged();
                }
            }

            public bool IsLowConfidence => Item.Confidence.GetRawConfidence() < 0;
            public string ConfidenceText => Item.Confidence.GetConfidence().GetLocalisedName();
            public string PathText => Item.GetDisplayName();
            public string UninstallerText
            {
                get
                {
                    var displayName = Item.Application?.DisplayName;
                    if (!string.IsNullOrEmpty(displayName)) return displayName;
                    var categoryName = Item.Source?.CategoryName;
                    return !string.IsNullOrEmpty(categoryName) ? categoryName : Localisable.NotAvailable;
                }
            }

            public IBrush ConfidenceBrush
            {
                get
                {
                    var conf = Item.Confidence.GetConfidence();
                    if (conf == ConfidenceLevel.VeryGood || conf == ConfidenceLevel.Good) return UiColors.SuccessBrush;
                    if (conf == ConfidenceLevel.Questionable) return UiColors.WarningBrush;
                    if (conf == ConfidenceLevel.Bad) return UiColors.DangerBrush;
                    return UiColors.TextSecondaryBrush;
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;

            public void Refresh()
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            }
        }

        private sealed class ConfidenceOption
        {
            public ConfidenceOption(ConfidenceLevel? level, string display)
            {
                Level = level;
                Display = display;
            }

            public ConfidenceLevel? Level { get; }
            public string Display { get; }
            public override string ToString() => Display;
        }

        private static readonly string BackupDateFormat =
            new CultureInfo("en-US", false).DateTimeFormat.SortableDateTimePattern.Replace(':', '-').Replace('T', '_');

        private readonly List<JunkRowVm> _allRows = new();
        private readonly List<ConfidenceOption> _confidenceOptions = new();
        private ConfidenceOption? _placeholderOption;
        private bool _confirmLowConfidenceMessageShown;
        private bool _suppress;
        private bool _accepted;
        private List<IJunkResult> _selectedJunk = new();

        public JunkRemoveWindow() : this(Array.Empty<IJunkResult>())
        {
        }

        public JunkRemoveWindow(IEnumerable<IJunkResult> junk)
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();

            var junkNodes = junk as IList<IJunkResult> ?? junk.ToList();
            foreach (var node in junkNodes)
                _allRows.Add(new JunkRowVm(node, OnRowCheckedChanged));

            SetupConfidenceOptions(junkNodes);

            _suppress = true;
            if (junkNodes.Count > 0 && junkNodes.All(x => x.Confidence.GetRawConfidence() < 0))
            {
                _confirmLowConfidenceMessageShown = true;
                HideLowConfidenceCheck.IsChecked = true;
                HideLowConfidenceCheck.IsEnabled = false;
            }
            else if (junkNodes.Count > 0 && junkNodes.All(x => x.Confidence.GetRawConfidence() >= 0))
            {
                HideLowConfidenceCheck.IsChecked = false;
                HideLowConfidenceCheck.IsEnabled = false;
            }

            _suppress = false;
            RebuildVisibleList();
            UpdateSummary();
        }

        private void SetupConfidenceOptions(IList<IJunkResult> junkNodes)
        {
            _placeholderOption = new ConfidenceOption(null, Localisable.JunkRemove_SelectionBoxText);
            _confidenceOptions.Add(_placeholderOption);
            _confidenceOptions.Add(new ConfidenceOption(ConfidenceLevel.VeryGood, ConfidenceLevel.VeryGood.GetLocalisedName()));
            _confidenceOptions.Add(new ConfidenceOption(ConfidenceLevel.Good, ConfidenceLevel.Good.GetLocalisedName()));
            _confidenceOptions.Add(new ConfidenceOption(ConfidenceLevel.Questionable, ConfidenceLevel.Questionable.GetLocalisedName()));
            _confidenceOptions.Add(new ConfidenceOption(ConfidenceLevel.Bad, ConfidenceLevel.Bad.GetLocalisedName()));
            _suppress = true;
            ConfidenceCombo.ItemsSource = _confidenceOptions;
            ConfidenceCombo.SelectedIndex = 0;
            _suppress = false;
        }

        private List<JunkRowVm> GetVisibleRows()
        {
            return _allRows.Where(x => !(HideLowConfidenceCheck.IsChecked == true && x.IsLowConfidence)).ToList();
        }

        private List<IJunkResult> GetSelectedJunk()
        {
            return GetVisibleRows().Where(x => x.IsChecked).Select(x => x.Item).ToList();
        }

        public IReadOnlyList<IJunkResult> SelectedJunk => _selectedJunk;

        private void RebuildVisibleList()
        {
            JunkList.ItemsSource = GetVisibleRows();
        }

        private void OnRowCheckedChanged()
        {
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            var visible = GetVisibleRows();
            var checkedCount = visible.Count(x => x.IsChecked);
            SelectionSummary.Text = $"{checkedCount} / {visible.Count} items selected";
            AcceptButton.IsEnabled = checkedCount > 0;
        }

        private void SetAllChecked(Func<JunkRowVm, bool> predicate)
        {
            _suppress = true;
            foreach (var row in GetVisibleRows())
                row.IsChecked = predicate(row);
            _suppress = false;
            UpdateSummary();
        }

        private void OnHideLowConfidenceChanged(object? sender, RoutedEventArgs e)
        {
            if (_suppress) return;
            if (HideLowConfidenceCheck.IsChecked != true && !_confirmLowConfidenceMessageShown)
            {
                _ = ConfirmUnhideLowConfidenceAsync();
                return;
            }

            RebuildVisibleList();
            UpdateSummary();
        }

        private async Task ConfirmUnhideLowConfidenceAsync()
        {
            var confirmed = await MessageBoxes.ConfirmLowConfidenceQuestionAsync(this);
            if (confirmed)
            {
                _confirmLowConfidenceMessageShown = true;
                RebuildVisibleList();
                UpdateSummary();
            }
            else
            {
                _suppress = true;
                HideLowConfidenceCheck.IsChecked = true;
                _suppress = false;
            }
        }

        private async void OnConfidenceSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;
            if (ConfidenceCombo.SelectedItem is not ConfidenceOption option || option.Level == null) return;

            var level = option.Level.Value;
            if ((level == ConfidenceLevel.Bad || level == ConfidenceLevel.Questionable) &&
                !await MessageBoxes.ConfirmLowConfidenceQuestionAsync(this))
            {
                ResetConfidenceCombo();
                return;
            }

            // Select all visible items at or above the chosen confidence, deselect the rest.
            _suppress = true;
            foreach (var row in GetVisibleRows())
                row.IsChecked = row.Item.Confidence.GetConfidence() >= level;
            _suppress = false;
            UpdateSummary();
            ResetConfidenceCombo();
        }

        private void ResetConfidenceCombo()
        {
            _suppress = true;
            ConfidenceCombo.SelectedItem = _placeholderOption;
            _suppress = false;
        }

        // ---------------------------------------------------------------------
        // Item actions
        // ---------------------------------------------------------------------

        private static void OpenJunkNodePreview(IJunkResult item, Window owner)
        {
            try
            {
                item.Open();
            }
            catch (Exception ex)
            {
                _ = MessageBoxes.GenericErrorAsync(owner, ex);
            }
        }

        private void OnOpenClick(object? sender, RoutedEventArgs e)
        {
            if (JunkList.SelectedItem is JunkRowVm row)
                OpenJunkNodePreview(row.Item, this);
        }

        private async void OnCopyClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                var items = JunkList.SelectedItems?.OfType<JunkRowVm>().Select(x => x.Item.ToLongString()).ToArray()
                            ?? Array.Empty<string>();
                if (items.Length > 0)
                {
                    var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                    if (clipboard != null)
                        await clipboard.SetTextAsync(string.Join(Environment.NewLine, items));
                }
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private async void OnDetailsClick(object? sender, RoutedEventArgs e)
        {
            if (JunkList.SelectedItem is not JunkRowVm row) return;
            await DisplayDetailsAsync(row.Item);
        }

        private async Task DisplayDetailsAsync(IJunkResult item)
        {
            var groups = item.Confidence.ConfidenceParts.GroupBy(part => part.Change > 0).ToList();
            var positives = Localisable.Empty;
            if (groups.Any(x => x.Key))
            {
                var items = groups.First(x => x.Key)
                    .Where(x => x.Reason.IsNotEmpty())
                    .Select(x => x.Reason)
                    .ToArray();
                if (items.Any())
                    positives = string.Join("\n", items);
            }

            var negatives = Localisable.Empty;
            if (groups.Any(x => !x.Key))
            {
                var items = groups.First(x => !x.Key)
                    .Where(x => x.Reason.IsNotEmpty())
                    .Select(x => x.Reason)
                    .ToArray();
                if (items.Any())
                    negatives = string.Join("\n", items);
            }

            var message = string.Format(CultureInfo.CurrentCulture, Localisable.JunkRemove_Details_Message,
                item.Confidence.GetRawConfidence(), positives, negatives);
            await CustomMessageBox.ShowDialogAsync(this,
                new MsgBoxSettings(Localisable.JunkRemove_Details_Title, item.GetDisplayName(), message, MsgIcon.Info, "OK"),
                null, true);
        }

        private void OnJunkDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (JunkList.SelectedItem is JunkRowVm row)
                OpenJunkNodePreview(row.Item, this);
        }

        private void OnJunkKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && JunkList.SelectedItem is JunkRowVm row)
            {
                OpenJunkNodePreview(row.Item, this);
                e.Handled = true;
            }
        }

        // ---------------------------------------------------------------------
        // Export / cancel / accept
        // ---------------------------------------------------------------------

        private async void OnExportClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (storage == null) return;
                var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export junk list",
                    SuggestedFileName = "JunkList.txt",
                    DefaultExtension = "txt",
                    FileTypeChoices = new[] { new FilePickerFileType("Text file") { Patterns = new[] { "*.txt" } }, FilePickerFileTypes.All }
                });
                var path = file?.TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) return;
                File.WriteAllLines(path, GetVisibleRows().Select(x => x.Item.ToLongString()).ToArray());
            }
            catch (Exception ex)
            {
                await MessageBoxes.ExportFailedAsync(ex.Message, this);
            }
        }

        private void OnCancelClick(object? sender, RoutedEventArgs e)
        {
            _accepted = false;
            Close();
        }

        private async void OnAcceptClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedJunk();
            IsEnabled = false;
            try
            {
                var filters = selected.OfType<FileSystemJunk>().Select(x => x.Path.FullName).Distinct().ToArray();
                if (!await AppUninstallerService.CheckForRunningProcessesAsync(filters, false, this))
                    return;

                if (selected.Any(x => x is not FileSystemJunk))
                {
                    if (Settings.Default.BackupLeftovers == YesNoAsk.Ask)
                    {
                        while (true)
                        {
                            var answer = await MessageBoxes.BackupRegistryQuestionAsync(this);
                            if (answer == MessageBoxes.PressedButton.Cancel)
                                return;
                            if (answer == MessageBoxes.PressedButton.No)
                                break;

                            var path = await MessageBoxes.SelectFolderAsync(Localisable.JunkRemoveWindow_SelectBackupDirectoryTitle, this);
                            if (string.IsNullOrEmpty(path))
                                return;
                            try
                            {
                                await CreateBackupAsync(path, selected);
                                Settings.Default.BackupLeftoversDirectory = path;
                                break;
                            }
                            catch (OperationCanceledException)
                            {
                                // Ask again
                            }
                        }
                    }
                    else if (Settings.Default.BackupLeftovers == YesNoAsk.Yes)
                    {
                        while (true)
                        {
                            var dir = Settings.Default.BackupLeftoversDirectory;
                            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                            {
                                try
                                {
                                    await CreateBackupAsync(dir, selected);
                                    break;
                                }
                                catch (OperationCanceledException)
                                {
                                    // Choose another directory/retry
                                }
                            }

                            dir = await MessageBoxes.SelectFolderAsync(Localisable.JunkRemoveWindow_SelectBackupDirectoryTitle, this);
                            if (string.IsNullOrEmpty(dir))
                            {
                                Settings.Default.BackupLeftoversDirectory = string.Empty;
                                Settings.Default.BackupLeftovers = YesNoAsk.Ask;
                                return;
                            }

                            Settings.Default.BackupLeftoversDirectory = dir;
                        }
                    }
                }

                _selectedJunk = selected;
                _accepted = true;
                Close();
            }
            finally
            {
                IsEnabled = true;
            }
        }

        private async Task CreateBackupAsync(string backupPath, List<IJunkResult> selected)
        {
            var dir = Path.Combine(backupPath, GetUniqueBackupName());
            if (string.IsNullOrEmpty(backupPath) || !Directory.Exists(backupPath))
            {
                await MessageBoxes.InfoAsync(
                    "The parent directory does not exist:" + Environment.NewLine + backupPath + Environment.NewLine +
                    "Please choose a different backup location.", "Backup failed", string.Empty, MsgIcon.Error, this);
                throw new OperationCanceledException();
            }

            try
            {
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException)
            {
                await MessageBoxes.InfoAsync(
                    "You do not have access to this path, choose a different path. If you use controlled folders, try turning them off or adding BCU to exclusions.",
                    "Backup failed", string.Empty, MsgIcon.Error, this);
                throw new OperationCanceledException();
            }

            try
            {
                FilesystemTools.CompressDirectory(dir, TimeSpan.FromMinutes(2));
            }
            catch
            {
                // compression is optional
            }

            await RunBackupAsync(dir, selected);
        }

        private async Task RunBackupAsync(string targetDir, List<IJunkResult> selected)
        {
            var failed = new List<string>();
            foreach (var junkNode in selected)
            {
                try
                {
                    junkNode.Backup(targetDir);
                }
                catch (Exception ex)
                {
                    var displayName = junkNode.GetDisplayName();
                    failed.Add(ex.Message + " - " + displayName);
                    Console.WriteLine($"Backup failed for item {displayName} with exception: {ex}");
                }
            }

            if (failed.Any())
            {
                failed.Sort();
                if (failed.Count > 6)
                    failed = failed.Take(5).Concat(new[] { "... (check log for the full list)" }).ToList();
                if (await MessageBoxes.BackupFailedQuestionAsync(string.Join("\n", failed.ToArray()), this) !=
                    MessageBoxes.PressedButton.Yes)
                    throw new OperationCanceledException();
            }
        }

        private static string GetUniqueBackupName()
        {
            return "BCU Backup " + DateTime.Now.ToString(BackupDateFormat, CultureInfo.InvariantCulture);
        }

        /// <summary>
        ///     Shows the junk window. Returns the selected junk items when confirmed, or null when cancelled.
        /// </summary>
        public static async Task<List<IJunkResult>?> ShowDialogAsync(Window? owner, IEnumerable<IJunkResult> junk)
        {
            var window = new JunkRemoveWindow(junk);
            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await window.ShowDialog(owner);
            }
            else
            {
                var tcs = new TaskCompletionSource<bool>();
                window.Closed += (_, _) => tcs.TrySetResult(window._accepted);
                window.Show();
                await tcs.Task;
            }

            return window._accepted ? window._selectedJunk : null;
        }
    }
}
