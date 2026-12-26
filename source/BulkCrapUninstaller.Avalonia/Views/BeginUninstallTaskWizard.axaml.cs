using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.IO;
using Klocman.Localising;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Avalonia.Views
{
    /// <summary>
    ///     Avalonia port of Forms.Wizards.BeginUninstallTaskWizard: related apps → confirmation → running apps →
    ///     settings → final check.
    /// </summary>
    public partial class BeginUninstallTaskWizard : Window
    {
        public sealed class RelatedAppVm : INotifyPropertyChanged
        {
            public RelatedAppVm(ApplicationUninstallerEntry entry, IEnumerable<ApplicationUninstallerEntry> relatedEntries)
            {
                Entry = entry;
                RelatedEntries = relatedEntries.OrderBy(x => x.DisplayName).ToList();
            }

            public ApplicationUninstallerEntry Entry { get; }
            public IReadOnlyList<ApplicationUninstallerEntry> RelatedEntries { get; }
            public bool IsEnabled { get; set; }
            public string DisplayName => Entry.DisplayName;
            public Bitmap? Icon => IconService.GetIcon(Entry);
            public string RelatedText => "Related to: " + string.Join(", ", RelatedEntries.Select(x => x.DisplayName));

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        public sealed class ConfirmationVm : INotifyPropertyChanged
        {
            public ConfirmationVm(BulkUninstallEntry entry)
            {
                Entry = entry;
                UninstallEnabled = true;
            }

            public BulkUninstallEntry Entry { get; }
            public bool UninstallEnabled { get; set; }
            public bool CanBeQuiet => Entry.UninstallerEntry.QuietUninstallPossible;

            public bool QuietEnabled
            {
                get => Entry.IsSilentPossible;
                set
                {
                    if (Entry.IsSilentPossible == value) return;
                    Entry.IsSilentPossible = value && CanBeQuiet;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QuietEnabled)));
                }
            }

            public string DisplayName => Entry.UninstallerEntry.DisplayName;
            public string InstallLocation => Entry.UninstallerEntry.InstallLocation;
            public Bitmap? Icon => IconService.GetIcon(Entry.UninstallerEntry);
            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private static readonly string[] PageHeadings =
        {
            "Related applications you might want to uninstall",
            "Confirm that everything below is safe to uninstall",
            "Some applications might need to be closed before uninstalling",
            "Change uninstallation settings",
            "Final check"
        };

        private ICollection<ApplicationUninstallerEntry> _selectedUninstallers = new List<ApplicationUninstallerEntry>();
        private List<ApplicationUninstallerEntry> _otherUninstallers = new();
        private int _previousPageNumber;
        private int _pageNumber;
        private bool _quiet;
        private bool _anyRelatedUninstallers;
        private bool _confirmed;
        private IReadOnlyList<BulkUninstallEntry> _results = Array.Empty<BulkUninstallEntry>();

        public BeginUninstallTaskWizard()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();
            Waiter.ShowIgnoreAndCancel = false;
        }

        public IReadOnlyList<BulkUninstallEntry> Results => _results;

        public void Initialize(ICollection<ApplicationUninstallerEntry> selectedUninstallers,
            ICollection<ApplicationUninstallerEntry> allUninstallers, bool quiet)
        {
            _quiet = quiet;
            _selectedUninstallers = selectedUninstallers;
            _otherUninstallers = allUninstallers
                .Except(_selectedUninstallers)
                .Where(x => !x.SystemComponent && !x.IsProtected)
                .ToList();

            var relatedUninstallers = _otherUninstallers.Select(
                x => new { Entry = x, Related = GetRelatedUninstallers(x, _selectedUninstallers).ToList() })
                .Where(x => x.Related.Any()).ToList();
            RelatedList.ItemsSource = relatedUninstallers
                .Select(x => new RelatedAppVm(x.Entry, x.Related))
                .OrderBy(x => x.RelatedEntries.FirstOrDefault()?.DisplayName ?? string.Empty)
                .ThenBy(x => x.Entry.DisplayName)
                .ToList();
            _anyRelatedUninstallers = relatedUninstallers.Any();
            _pageNumber = _anyRelatedUninstallers ? 0 : 1;
        }

        private static IEnumerable<ApplicationUninstallerEntry> GetRelatedUninstallers(
            ApplicationUninstallerEntry thisUninstaller, IEnumerable<ApplicationUninstallerEntry> other)
        {
            return other.Where(y => ApplicationEntryTools.AreEntriesRelated(thisUninstaller, y, -3));
        }

        private List<BulkUninstallEntry> ConvertToTaskEntries(IEnumerable<ApplicationUninstallerEntry> targets)
        {
            var targetList = new List<BulkUninstallEntry>();
            foreach (var target in targets)
            {
                var tempStatus = UninstallStatus.Waiting;
                if (!target.IsValid)
                    tempStatus = UninstallStatus.Invalid;
                else if (!Settings.Default.AdvancedDisableProtection && target.IsProtected)
                    tempStatus = UninstallStatus.Protected;
                var silentPossible = _quiet && target.QuietUninstallPossible;
                targetList.Add(new BulkUninstallEntry(target, silentPossible, tempStatus));
            }

            return targetList;
        }

        private static List<BulkUninstallEntry> SortTaskEntryList(List<BulkUninstallEntry> taskEntries)
        {
            return Settings.Default.AdvancedIntelligentUninstallerSorting
                ? AppUninstallerService.SortIntelligently(taskEntries).ToList()
                : taskEntries.OrderBy(x => x.UninstallerEntry.DisplayName).ToList();
        }

        private void ShowPage(int page)
        {
            PageRelated.IsVisible = page == 0;
            PageConfirmation.IsVisible = page == 1;
            PageRunningApps.IsVisible = page == 2;
            PageSettings.IsVisible = page == 3;
            PageFinal.IsVisible = page == 4;
            HeadingText.Text = PageHeadings[page];
            ProgressText.Text = $"{page + 1} / 5";
        }

        private void UpdatePageButtons()
        {
            PrevButton.IsEnabled = _pageNumber > 0 && (_pageNumber != 1 || _anyRelatedUninstallers);
            NextButton.IsEnabled = true;
            var isFinalPage = _pageNumber == 4;
            NextLabel.Text = isFinalPage ? "BEGIN UNINSTALLATION" : "Continue";
            NextGlyph.Text = isFinalPage ? "\uE768" : "\uE72A";
            ToolTip.SetTip(NextButton, isFinalPage ? "Start uninstalling the selected applications" : "Go to the next page");
        }

        /// <summary>Applies side effects of entering a page and returns a page number to redirect to, if any.</summary>
        private async Task<int?> ApplyPageStateAsync(int page)
        {
            switch (page)
            {
                case 0:
                    return null;
                case 1:
                {
                    if (page == 1 && _anyRelatedUninstallers && _pageNumber == 1 && _previousPageNumber == 0)
                    {
                        // Coming from the related page: collect checked related apps.
                        var additionals = (RelatedList.ItemsSource as IEnumerable<RelatedAppVm> ?? Enumerable.Empty<RelatedAppVm>())
                            .Where(x => x.IsEnabled).Select(x => x.Entry);
                        var taskEntries = ConvertToTaskEntries(_selectedUninstallers.Concat(additionals));
                        taskEntries = SortTaskEntryList(taskEntries);
                        ConfirmationList.ItemsSource = taskEntries.Select(x => new ConfirmationVm(x)).ToList();
                    }
                    else if (ConfirmationList.ItemsSource == null)
                    {
                        var taskEntries = SortTaskEntryList(ConvertToTaskEntries(_selectedUninstallers));
                        ConfirmationList.ItemsSource = taskEntries.Select(x => new ConfirmationVm(x)).ToList();
                    }

                    return null;
                }
                case 2:
                {
                    var selectedTaskEntries = GetEnabledConfirmationEntries();
                    if (!selectedTaskEntries.Any())
                    {
                        await MessageBoxes.NoUninstallersSelectedInfoAsync(this);
                        return 1;
                    }

                    var relatedPids = AppUninstallerService.GetRelatedProcessIds(
                        selectedTaskEntries.Select(x => x.UninstallerEntry), !_quiet);
                    if (relatedPids.Length == 0)
                        return _previousPageNumber < 2 ? 3 : 1;
                    Waiter.Initialize(relatedPids, !_quiet);
                    Waiter.StartUpdating();
                    return null;
                }
                case 3:
                    Waiter.StopUpdating();
                    return null;
                case 4:
                    Waiter.StopUpdating();
                    var taskEntriesFinal = GetEnabledConfirmationEntries().ToList();
                    LabelApps.Text = string.Join(", ", taskEntriesFinal.Select(x => x.UninstallerEntry.DisplayName).OrderBy(x => x).ToArray());
                    LabelTotalSize.Text = FileSize.SumFileSizes(taskEntriesFinal.Select(x => x.UninstallerEntry.EstimatedSize)).ToString();
                    LabelConcurrentEnabled.Text = Settings.Default.UninstallConcurrency.ToYesNo();
                    LabelFilesStillUsed.Text = Waiter.ProcessesStillRunning.ToYesNo();
                    LabelRestorePoint.Text = (SysRestore.SysRestoreAvailable() ? Settings.Default.MessagesRestorePoints : YesNoAsk.No).GetLocalisedName();
                    LabelWillBeSilent.Text = _quiet.ToYesNo();
                    LabelOther.Text = Settings.Default.AdvancedSimulate ? "Simulating" : "-";
                    return null;
                default:
                    return null;
            }
        }

        private List<BulkUninstallEntry> GetEnabledConfirmationEntries()
        {
            return (ConfirmationList.ItemsSource as IEnumerable<ConfirmationVm> ?? Enumerable.Empty<ConfirmationVm>())
                .Where(x => x.UninstallEnabled)
                .Select(x => x.Entry)
                .ToList();
        }

        private async Task GoToPageAsync(int page)
        {
            if (_pageNumber == 2) Waiter.StopUpdating();
            page = Math.Clamp(page, 0, 4);
            _pageNumber = page;
            ShowPage(page);
            var redirect = await ApplyPageStateAsync(page);
            if (redirect.HasValue)
            {
                await GoToPageAsync(redirect.Value);
                return;
            }

            UpdatePageButtons();
            _previousPageNumber = _pageNumber;
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            _ = GoToPageAsync(_pageNumber);
        }

        protected override void OnClosed(EventArgs e)
        {
            Waiter.StopUpdating();
            SettingsControl.Detach();
            if (!_confirmed)
                SystemRestoreService.CancelSysRestore();
            base.OnClosed(e);
        }

        private async void OnNextClick(object? sender, RoutedEventArgs e)
        {
            if (_pageNumber == 4)
            {
                _results = GetEnabledConfirmationEntries().ToArray();
                _confirmed = true;
                Close();
                return;
            }

            await GoToPageAsync(_pageNumber + 1);
        }

        private async void OnPrevClick(object? sender, RoutedEventArgs e)
        {
            await GoToPageAsync(_pageNumber - 1);
        }

        private void OnExitClick(object? sender, RoutedEventArgs e)
        {
            _confirmed = false;
            Close();
        }

        private void OnSmartSortClick(object? sender, RoutedEventArgs e)
        {
            var entries = (ConfirmationList.ItemsSource as IEnumerable<ConfirmationVm> ?? Enumerable.Empty<ConfirmationVm>()).ToList();
            var sorted = AppUninstallerService.SortIntelligently(entries, x => x.Entry).ToList();
            ConfirmationList.ItemsSource = sorted;
        }

        public static async Task<IReadOnlyList<BulkUninstallEntry>?> ShowDialogAsync(Window? owner,
            ICollection<ApplicationUninstallerEntry> selectedUninstallers,
            ICollection<ApplicationUninstallerEntry> allUninstallers, bool quiet)
        {
            var wizard = new BeginUninstallTaskWizard();
            wizard.Initialize(selectedUninstallers, allUninstallers, quiet);
            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await wizard.ShowDialog(owner);
            }
            else
            {
                var tcs = new TaskCompletionSource<bool>();
                wizard.Closed += (_, _) => tcs.TrySetResult(wizard._confirmed);
                wizard.Show();
                await tcs.Task;
            }

            return wizard._confirmed ? wizard.Results : null;
        }
    }
}
