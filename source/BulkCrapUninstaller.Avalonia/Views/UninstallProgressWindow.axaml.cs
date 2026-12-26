using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Media;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.Forms.Tools;
using Klocman.Localising;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Avalonia.Views
{
    /// <summary>Avalonia port of Forms.Windows.UninstallProgressWindow.</summary>
    public partial class UninstallProgressWindow : Window
    {
        public sealed class TaskEntryVm : INotifyPropertyChanged
        {
            public TaskEntryVm(BulkUninstallEntry entry)
            {
                Entry = entry;
            }

            public BulkUninstallEntry Entry { get; }
            public string DisplayName => Entry.UninstallerEntry.DisplayName ?? string.Empty;
            public Bitmap? Icon => IconService.GetIcon(Entry.UninstallerEntry);
            public string StatusText => Entry.CurrentStatus.GetLocalisedName();
            public string QuietText => Entry.IsSilentPossible.ToYesNo();
            public string IdText => Entry.Id.ToString();

            public IBrush StatusBrush => Entry.CurrentStatus switch
            {
                UninstallStatus.Uninstalling => UiColors.AccentBrush,
                UninstallStatus.Completed => UiColors.SuccessBrush,
                UninstallStatus.Failed => UiColors.DangerBrush,
                UninstallStatus.Skipped => UiColors.WarningBrush,
                UninstallStatus.Protected => new SolidColorBrush(Color.Parse("#C08CFF")),
                UninstallStatus.Invalid => UiColors.TextTertiaryBrush,
                UninstallStatus.Paused => UiColors.WarningBrush,
                _ => UiColors.TextSecondaryBrush
            };

            public string StatusGlyph => Entry.CurrentStatus switch
            {
                UninstallStatus.Uninstalling => "\uE895",
                UninstallStatus.Completed => "\uE73E",
                UninstallStatus.Failed => "\uE711",
                UninstallStatus.Skipped => "\uE72A",
                UninstallStatus.Protected => "\uE72E",
                UninstallStatus.Invalid => "\uE7BA",
                UninstallStatus.Paused => "\uE769",
                _ => "\uE823"
            };

            public event PropertyChangedEventHandler? PropertyChanged;

            public void Refresh()
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            }
        }

        private static Func<IEnumerable<ApplicationUninstallerEntry>, Task<bool>>? _uninstallManuallyAction;

        private readonly ObservableCollection<TaskEntryVm> _entries = new();
        private readonly DispatcherTimer _sleepTimer = new() { Interval = TimeSpan.FromSeconds(1) };
        private BulkUninstallTask? _status;
        private int _sleepTimePassed;
        private bool _finishedHandled;
        private bool _updating;
        private bool _closingConfirmed;
        private IntPtr _windowHandle;
        private bool _preventShutdownRegistered;

        public UninstallProgressWindow()
        {
            InitializeComponent();
            EntriesList.ItemsSource = _entries;
            _sleepTimer.Tick += OnSleepTick;
            WalkAwayTitle.Text = Localisable.MessageBoxes_CanWalkAwayInfo_Message;
            WalkAwayText.Text = Localisable.MessageBoxes_CanWalkAwayInfo_Details;
            FinishSleepCheck.IsVisible = true;
            FinishSleepCheck.IsChecked = false;
        }

        private IEnumerable<TaskEntryVm> SelectedEntries => EntriesList.SelectedItems?.OfType<TaskEntryVm>() ?? Enumerable.Empty<TaskEntryVm>();

        /// <summary>Shows the uninstall dialog for the given task (the task should already be started).</summary>
        public static async Task ShowUninstallDialogAsync(Window? owner, BulkUninstallTask status,
            Func<IEnumerable<ApplicationUninstallerEntry>, Task<bool>> uninstallManuallyAction)
        {
            _uninstallManuallyAction = uninstallManuallyAction;
            var window = new UninstallProgressWindow { _status = status };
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

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);

            try
            {
                _windowHandle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (_windowHandle != IntPtr.Zero)
                {
                    UpdateSleepPrevention();
                    Settings.Default.SettingBinder.Subscribe((_, args) => UpdateSleepPrevention(), x => x.UninstallPreventShutdown, this);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            if (_status == null) return;
            Progress.Maximum = Math.Max(1, _status.AllUninstallersList.Count);
            foreach (var entry in _status.AllUninstallersList)
                _entries.Add(new TaskEntryVm(entry));
            _status.OnStatusChanged += OnTaskStatusChanged;
            RefreshEntries();
            UpdateRunningState();
            if (_status.Finished)
                _ = HandleTaskFinishedAsync();
        }

        private void UpdateSleepPrevention()
        {
            try
            {
                if (_windowHandle == IntPtr.Zero) return;
                if (Settings.Default.UninstallPreventShutdown)
                {
                    SleepControls.PreventSleepOrShutdown(_windowHandle, "Bulk uninstallation is in progress.");
                    _preventShutdownRegistered = true;
                }
                else if (_preventShutdownRegistered)
                {
                    SleepControls.AllowSleepOrShutdown(_windowHandle);
                    _preventShutdownRegistered = false;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _sleepTimer.Stop();
            if (_status != null)
                _status.OnStatusChanged -= OnTaskStatusChanged;
            try
            {
                if (_windowHandle != IntPtr.Zero)
                    SleepControls.AllowSleepOrShutdown(_windowHandle);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            Settings.Default.SettingBinder.RemoveHandlers(this);
            _status?.Dispose();
            base.OnClosed(e);
        }

        private void OnTaskStatusChanged(object? sender, EventArgs e)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_status == null) return;
                if (_status.Finished)
                {
                    RefreshEntries();
                    _ = HandleTaskFinishedAsync();
                }
                else
                {
                    ScheduleRunningStateUpdate();
                }
            });
        }

        private void ScheduleRunningStateUpdate()
        {
            if (_updating) return;
            _updating = true;
            DispatcherTimer.RunOnce(() =>
            {
                _updating = false;
                RefreshEntries();
                UpdateRunningState();
            }, TimeSpan.FromMilliseconds(80));
        }

        private void RefreshEntries()
        {
            foreach (var vm in _entries)
                vm.Refresh();
        }

        private void UpdateRunningState()
        {
            if (_status == null) return;
            try
            {
                var uninstList = _status.AllUninstallersList;
                if (!uninstList.Any())
                {
                    StatusLabel.Text = Localisable.MainWindow_Statusbar_StatusReady;
                    return;
                }

                // Walk-away notice: only silent uninstallers remain active
                var onlySilentRemaining =
                    uninstList.Any(x => !x.IsSilentPossible) &&
                    !uninstList.Any(x => !x.IsSilentPossible &&
                                         (x.CurrentStatus == UninstallStatus.Waiting || x.CurrentStatus == UninstallStatus.Uninstalling)) &&
                    uninstList.Any(x => x.IsSilentPossible &&
                                        (x.CurrentStatus == UninstallStatus.Waiting || x.CurrentStatus == UninstallStatus.Uninstalling));
                WalkAwayBanner.IsVisible = onlySilentRemaining;

                CloseButton.IsEnabled = true;
                CloseLabel.Text = Buttons.ButtonCancel;
                CloseGlyph.Text = "\uE711";

                var progress = uninstList.Count(x => x.CurrentStatus != UninstallStatus.Waiting);
                var statusString = string.Join("; ",
                    uninstList.Where(x => x.CurrentStatus == UninstallStatus.Uninstalling)
                        .Select(x => x.UninstallerEntry.DisplayName)
                        .ToArray());
                StatusLabel.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture, "{0} {1}/{2}: {3}",
                    Localisable.UninstallProgressWindow_Uninstalling, progress, uninstList.Count, statusString);
                Progress.IsIndeterminate = false;
                Progress.Value = Math.Max(0, Math.Min(Progress.Maximum, progress - 1));
            }
            catch
            {
                Progress.IsIndeterminate = true;
            }
        }

        private async Task HandleTaskFinishedAsync()
        {
            if (_status == null || _finishedHandled) return;
            _finishedHandled = true;
            _sleepTimer.Stop();

            if (!_status.Aborted && _status.Configuration.PreferQuiet)
            {
                var failedSilent = _status.AllUninstallersList
                    .Where(x => x.CurrentStatus == UninstallStatus.Failed && x.IsSilentPossible).ToList();
                if (failedSilent.Count > 0 &&
                    await MessageBoxes.AskToRetryFailedQuietAsLoudAsync(this, failedSilent.Select(x => x.UninstallerEntry.DisplayName)))
                {
                    foreach (var uninstallEntry in failedSilent)
                    {
                        uninstallEntry.Reset();
                        uninstallEntry.IsSilentPossible = false;
                    }

                    _finishedHandled = false;
                    RefreshEntries();
                    _status.Start();
                    return;
                }
            }

            StatusLabel.Text = Localisable.UninstallProgressWindow_TaskDoneNextStep;
            Progress.IsIndeterminate = false;
            Progress.Value = Progress.Maximum;
            CloseLabel.Text = Buttons.ButtonClose;
            CloseGlyph.Text = "\uE711";
            CloseButton.IsEnabled = true;
            HeaderGlyph.Text = "\uE73E";
            HeaderGlyph.Foreground = UiColors.SuccessBrush;
            WalkAwayBanner.IsVisible = false;
            try
            {
                SystemSounds.Exclamation.Play();
            }
            catch
            {
                // sound is optional
            }

            if (FinishSleepCheck.IsChecked == true)
            {
                _sleepTimePassed = 0;
                _sleepTimer.Start();
                UpdateSleepLabel();
            }
        }

        private void UpdateSleepLabel()
        {
            const int sleepDelay = 30;
            StatusLabel.Text = Localisable.UninstallProgressWindow_TaskDone + Environment.NewLine +
                               string.Format(Localisable.UninstallProgressWindow_StatusPuttingToSleepInSeconds, Math.Max(0, sleepDelay - _sleepTimePassed));
        }

        private void OnSleepTick(object? sender, EventArgs e)
        {
            if (_status == null || !_status.Finished || FinishSleepCheck.IsChecked != true)
            {
                _sleepTimePassed = 0;
                _sleepTimer.Stop();
                return;
            }

            _sleepTimePassed++;
            const int sleepDelay = 30;
            UpdateSleepLabel();
            if (_sleepTimePassed > sleepDelay)
            {
                FinishSleepCheck.IsChecked = false;
                FinishSleepCheck.IsEnabled = false;
                _sleepTimer.Stop();
                if (_windowHandle != IntPtr.Zero)
                    SleepControls.AllowSleepOrShutdown(_windowHandle);
                SleepControls.PutToSleep();
            }
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
            base.OnClosing(e);
            if (_status == null || _closingConfirmed) return;

            if (_status.Finished || _status.Aborted)
            {
                _status.Dispose();
                return;
            }

            e.Cancel = true;
            _ = ConfirmStopAsync();
        }

        private async Task ConfirmStopAsync()
        {
            if (_status == null) return;
            if (await MessageBoxes.TaskStopConfirmationAsync(this) == MessageBoxes.PressedButton.Yes)
            {
                _status.Aborted = true;
                CloseButton.IsEnabled = false;
                StatusLabel.Text = "Cancelling...";
            }
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e)
        {
            if (_status != null && (_status.Finished || _status.Aborted))
                _closingConfirmed = true;
            Close();
        }

        private void OnEntrySelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            UpdateSelectionButtons();
        }

        private void UpdateSelectionButtons()
        {
            var ste = SelectedEntries.ToList();
            FolderOpenButton.IsEnabled = ste.Any(x => x.Entry.UninstallerEntry.InstallLocation.IsNotEmpty());
            PropertiesButton.IsEnabled = ste.Any();
            RunButton.IsEnabled = ste.Any(x =>
                x.Entry.CurrentStatus == UninstallStatus.Waiting || x.Entry.CurrentStatus == UninstallStatus.Failed ||
                x.Entry.CurrentStatus == UninstallStatus.Skipped);
            SkipButton.IsEnabled = ste.Any(x =>
                x.Entry.CurrentStatus != UninstallStatus.Skipped && x.Entry.CurrentStatus != UninstallStatus.Completed &&
                x.Entry.CurrentStatus != UninstallStatus.Invalid && x.Entry.CurrentStatus != UninstallStatus.Protected &&
                !(x.Entry.CurrentStatus == UninstallStatus.Uninstalling &&
                  x.Entry.UninstallerEntry.UninstallerKind == UninstallerType.Msiexec));
            TerminateButton.IsEnabled = ste.Any(x => x.Entry.CurrentStatus == UninstallStatus.Uninstalling);
            ManualButton.IsEnabled = ste.Any();
        }

        private async void OnSettingsClick(object? sender, RoutedEventArgs e)
        {
            await SettingsWindow.ShowDialogAsync(this, SettingsTab.Uninstallation);
            if (_status == null) return;
            _status.OneLoudLimit = Settings.Default.UninstallConcurrentOneLoud;
            _status.ConcurrentUninstallerCount = Settings.Default.UninstallConcurrency
                ? Settings.Default.UninstallConcurrentMaxCount
                : 1;
        }

        private async void OnPropertiesClick(object? sender, RoutedEventArgs e)
        {
            var items = SelectedEntries.Select(x => x.Entry.UninstallerEntry).ToList();
            if (items.Count == 0) return;
            await PropertiesWindow.ShowPropertiesDialogAsync(this, items);
        }

        private async void OnFolderOpenClick(object? sender, RoutedEventArgs e)
        {
            var sourceDirs = SelectedEntries.Select(x => x.Entry.UninstallerEntry)
                .Where(x => x.InstallLocation.IsNotEmpty())
                .Select(y => y.InstallLocation).ToList();
            if (sourceDirs.Count == 0) return;
            if (await MessageBoxes.OpenDirectoriesMessageBoxAsync(sourceDirs.Count, this))
            {
                try
                {
                    sourceDirs.ForEach(x => Process.Start(new ProcessStartInfo(x) { UseShellExecute = true }));
                }
                catch (Exception ex)
                {
                    await MessageBoxes.OpenDirectoryErrorAsync(ex, this);
                }
            }
        }

        private void OnRunClick(object? sender, RoutedEventArgs e)
        {
            if (_status == null) return;
            var selected = SelectedEntries.ToList();
            var running = selected.Where(x => x.Entry.IsRunning).ToList();
            var notRunning = selected.Where(x => !x.Entry.IsRunning).ToList();
            if (running.Count > 0)
            {
                _ = MessageBoxes.ForceRunUninstallFailedErrorAsync(this, running.Select(x => x.Entry.UninstallerEntry.DisplayName).OrderBy(x => x));
                return;
            }

            if (notRunning.Count == 0) return;
            foreach (var target in notRunning)
            {
                target.Entry.Reset();
                target.Entry.IsSilentPossible = false;
            }

            RefreshEntries();
            UpdateRunningState();
            if (_status.Finished)
            {
                _finishedHandled = false;
                _status.Start();
            }
        }

        private void OnSkipClick(object? sender, RoutedEventArgs e)
        {
            foreach (var entry in SelectedEntries.ToList())
                entry.Entry.SkipWaiting(false);
            RefreshEntries();
        }

        private void OnTerminateClick(object? sender, RoutedEventArgs e)
        {
            foreach (var entry in SelectedEntries.ToList())
                entry.Entry.SkipWaiting(true);
            RefreshEntries();
        }

        private async void OnManualUninstallClick(object? sender, RoutedEventArgs e)
        {
            if (_status == null || _uninstallManuallyAction == null) return;
            var selected = SelectedEntries.ToList();
            var running = selected.Where(x => x.Entry.IsRunning).ToList();
            if (running.Count > 0)
            {
                await MessageBoxes.ForceRunUninstallFailedErrorAsync(this, running.Select(x => x.Entry.UninstallerEntry.DisplayName).OrderBy(x => x));
                return;
            }

            var notRunning = selected.Where(x => !x.Entry.IsRunning).ToList();
            if (notRunning.Count == 0) return;

            foreach (var bulkUninstallEntry in notRunning)
                bulkUninstallEntry.Entry.Pause();

            // The manual uninstall finishes once all selected entries are processed; the junk dialog opens afterwards.
            var result = await _uninstallManuallyAction(notRunning.Select(x => x.Entry.UninstallerEntry));
            foreach (var bulkUninstallEntry in notRunning)
            {
                if (result)
                    bulkUninstallEntry.Entry.ForceFinished();
                else
                    bulkUninstallEntry.Entry.Resume();
            }

            RefreshEntries();
            UpdateRunningState();
        }

        private void OnHelpClick(object? sender, RoutedEventArgs e)
        {
            MessageBoxes.DisplayHelp();
        }

        private void OnSleepCheckChanged(object? sender, RoutedEventArgs e)
        {
            if (_status != null && _status.Finished && FinishSleepCheck.IsChecked == true)
            {
                _sleepTimePassed = 0;
                _sleepTimer.Start();
                UpdateSleepLabel();
            }
            else
            {
                _sleepTimer.Stop();
            }
        }
    }
}
