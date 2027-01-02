using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BulkCrapUninstaller.Avalonia.Controls;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Models;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Functions.Ratings;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Functions.Tracking;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Binding.Settings;
using Klocman.Events;
using Klocman.Extensions;
using Klocman.Forms.Tools;
using Klocman.IO;
using Klocman.Localising;
using Klocman.Native;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Controls;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Lists;
using UninstallTools.Startup;
using UninstallTools.Uninstaller;
using ColumnDefinition = BulkCrapUninstaller.Avalonia.Models.ColumnDefinition;

namespace BulkCrapUninstaller.Avalonia.Views
{
    /// <summary>
    ///     Avalonia Fluent (dark) main window. Every feature of the WinForms MainWindow is preserved: application list
    ///     with sorting/grouping/checkboxes/column chooser, search + basic + advanced filtering, treemap, context menus,
    ///     hotkeys, quick filters, uninstall / junk removal flows, settings, updates, ratings and usage tracking.
    /// </summary>
    public partial class MainWindow : Window
    {
        internal static string CertificateCacheFilename { get; } = Path.Combine(Program.AssemblyLocation.FullName, "CertCache.xml");
        internal static CertificateCache CertificateCache { get; } = new(CertificateCacheFilename);

        /// <summary>Column order used by the original ObjectListView (for compatible sort/column state storage).</summary>
        private static readonly ColumnId[] OriginalColumnOrder =
        {
            ColumnId.DisplayName, ColumnId.Publisher, ColumnId.Certificate, ColumnId.Rating, ColumnId.DisplayVersion,
            ColumnId.InstallDate, ColumnId.Size, ColumnId.Startup, ColumnId.Is64, ColumnId.UninstallString,
            ColumnId.About, ColumnId.InstallSource, ColumnId.InstallLocation, ColumnId.UninstallerKind,
            ColumnId.SystemComponent, ColumnId.Integrity, ColumnId.Protected, ColumnId.RegistryKeyName, ColumnId.Guid,
            ColumnId.QuietUninstallString, ColumnId.CustomNote
        };

        private sealed class ColumnStateItem
        {
            [JsonConverter(typeof(JsonStringEnumConverter))]
            public ColumnId Id { get; set; }

            public double Width { get; set; }
            public bool Visible { get; set; }
            public int Order { get; set; }
        }

        private sealed class ColumnStateFile
        {
            public List<ColumnStateItem> Columns { get; set; } = new();
        }

        private readonly Settings _settings = Settings.Default;
        private readonly SettingBinder<Settings> _binder;
        private readonly List<ColumnDefinition> _columns;
        private readonly List<UninstallerRow> _allRows = new();
        private readonly FilterCondition _searchCondition = new(string.Empty);
        private readonly DispatcherTimer _filterThrottle = new() { Interval = TimeSpan.FromMilliseconds(300) };
        private readonly string _mainTitleBarText = "Bulk Crap Uninstaller";

        private AppUninstallerService _appUninstaller = null!;
        private UninstallerListPostProcesser? _postProcesser;
        private List<UninstallerRow> _filteredRows = new();
        private ColumnId _sortColumn = ColumnId.DisplayName;
        private bool _sortAscending = true;
        private bool _firstRefreshDone;
        private bool _listLoading;
        private bool _refreshRequestedWhileLoading;
        private int _busyLockCount;
        private bool _allowClose;
        private bool _filterThrottlePending;
        private bool _suppressRowEvents;
        private bool _disposed;
        private DebugWindow? _debugWindow;
        private bool _shownFirstRunUi;
        private int _filterGeneration;
        private int _settingsBatchDepth;
        private Point? _floatingLegendPosition;
        private bool _draggingLegend;
        private Point _legendDragOffset;

        private bool _anyStoreApps;
        private bool _anyWinFeatures;
        private bool _anyOrphans;
        private bool _anyProtected;
        private bool _anySysComponents;
        private bool _anyUpdates;
        private bool _anyInvalid;
        private bool _anyTweaks;

        private string? _previousLegendState;

        public MainWindow()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();
            _binder = _settings.SettingBinder;

            MessageBoxes.DefaultOwner = this;
            WindowHelper.DefaultOwner = this;

            // Color legend hosts: sidebar card, plus a draggable floating overlay when the sidebar is hidden.
            SidebarLegend.CloseRequested += OnCloseLegendClick;
            FloatingLegend.CloseRequested += OnCloseLegendClick;
            FloatingLegend.ShowDragHint = true;
            FloatingLegend.Cursor = new Cursor(StandardCursorType.SizeAll);
            ToolTip.SetTip(FloatingLegend, "Drag to move the legend. Click ✕ to hide it.");
            FloatingLegend.PointerPressed += OnFloatingLegendPointerPressed;
            FloatingLegend.PointerMoved += OnFloatingLegendPointerMoved;
            FloatingLegend.PointerReleased += OnFloatingLegendPointerReleased;
            FloatingLegend.PointerCaptureLost += (_, _) => _draggingLegend = false;
            FloatingLegend.SizeChanged += (_, _) =>
            {
                if (FloatingLegend.IsVisible) PositionFloatingLegend(false);
            };
            FloatingLegendCanvas.SizeChanged += (_, _) =>
            {
                if (FloatingLegend.IsVisible) PositionFloatingLegend(false);
            };

            // Title bar text (same format as the original: version + portable/64bit/ARM/debug tags)
            Assembly.GetExecutingAssembly().Modules.First().GetPEKind(out _, out var ifmachine);
            var isProbablyArm64 = !Enum.IsDefined(typeof(ImageFileMachine), ifmachine);
            _mainTitleBarText = "Bulk Crap Uninstaller"
                .Append(" v", Program.AssemblyVersion.ToString(Program.AssemblyVersion.Build != 0 ? 3 : 2))
                .AppendIf(!Program.IsInstalled, " ", Localisable.StrIsPortable)
                .AppendIf(ProcessTools.Is64BitProcess, " ", Localisable.Str64Bit)
                .AppendIf(isProbablyArm64, " ", "ARM")
                .AppendIf(Program.EnableDebug, " ", Localisable.StrDebug);
            Title = _mainTitleBarText;
            BrandVersionText.Text = "v" + Program.AssemblyVersion.ToString(3);
            Console.WriteLine(_mainTitleBarText);

            _columns = ColumnCatalog.CreateDefaults();
            LoadColumnState();
            _sortColumn = LoadSortColumn();

            // Table view
            TableView.RowsControl.ContextMenu = ListContextMenu;
            TableView.SortRequested += OnSortRequested;
            TableView.HeaderMenuRequested += OnHeaderMenuRequested;
            TableView.VisualSelectionChanged += (_, _) => OnVisualSelectionChanged();
            TableView.RatingClicked += (_, row) => _ = RateEntriesAsync(new[] { row.Entry });
            TableView.RowDoubleClicked += OnRowDoubleClicked;
            TableView.SetColumns(_columns.Where(x => x.Visible));
            TableView.SetEmptyMessage(string.Empty);

            // Search / filter editor
            FilterEditor.TargetFilterCondition = _searchCondition;
            FilterEditor.ConditionChanged += OnSearchConditionChanged;

            // Advanced uninstall list editor
            ListEditor.SelectedEntryGetter = () => GetSelectedEntries().ToList();
            ListEditor.CurrentListChanged += (_, _) => OnListEditorCurrentListChanged();
            ListEditor.FiltersChanged += (_, _) => OnListEditorFiltersChanged();
            ListEditor.UnsavedChangesChanged += (_, _) => RefreshTitleBar();
            ListEditor.FileNameChanged += (_, _) =>
            {
                RefreshTitleBar();
                ListEditor.RefreshFileNameDisplaySafe();
            };

            // Treemap
            TreeMap.SliceClicked += OnTreeMapSliceClicked;
            TreeMap.SliceRightClicked += OnTreeMapSliceRightClicked;
            TreeMap.SliceHovered += OnTreeMapSliceHovered;
            TreeMap.SliceLeave += (_, _) => ResetHoverStatus();

            // Throttled filtering (same 500ms style throttle as the original)
            _filterThrottle.Tick += (_, _) =>
            {
                _filterThrottle.Stop();
                if (_filterThrottlePending)
                {
                    _filterThrottlePending = false;
                    UpdateFilterAndView();
                }
            };

            // Uninstaller engine (reuses the same flows as the WinForms AppUninstaller)
            _appUninstaller = new AppUninstallerService(InitiateListRefresh, LockApplication, SetVisibleForUninstall, this);

            if (_settings.CacheCertificates)
                CertificateCache.LoadCertificateCache();
            _postProcesser = new UninstallerListPostProcesser(OnPostProcessRefresh, CertificateCache)
            {
                UninstallerFileLock = _appUninstaller.PublicUninstallLock
            };
            _postProcesser.UninstallerPostprocessingProgressUpdate += OnPostProcessProgress;

            // Tracking (anonymous usage statistics)
            UsageManager.DataSender = new DatabaseStatSender(_settings.MiscUserId);
            try
            {
                new UsageTracker().Register();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            RatingService.Instance.RatingsUpdated += OnRatingsUpdated;

            // Misc UI flags
            DebugMenuItem.IsEnabled = Program.EnableDebug;
            DebugMenuItem.IsVisible = Program.EnableDebug;
            if (Program.EnableDebug)
                _settings.AdvancedSimulate = true;
            ToolTip.SetTip(FilterEditor, "Search, compare or filter the application list. Use Advanced filtering for saved filter lists.");

            // Create rows for every visible column (will be rebuilt after refresh)
            ApplyColumnsToRows(rebuildRows: false);

            SizeChanged += (_, args) =>
            {
                if (WindowState == WindowState.Normal && args.NewSize.Width >= MinWidth && args.NewSize.Height >= MinHeight)
                    _lastNormalSize = args.NewSize;
            };
            SubscribeToSettings();
            LoadWindowPlacement();
            RefreshSidebarVisibility();
            ApplyViewOptions();
            UpdateMenuChecks();
            UpdateStatusText(string.Empty);
            RefreshTotals();
            RefreshSelectionState();
            UpdateTreemapFromFiltered();

            Closing += OnMainClosing;
            Closed += OnMainClosed;
            Opened += OnMainOpened;
            KeyDown += OnMainKeyDown;
        }

        // =====================================================================
        // Hotkeys (ported from SetupHotkeys / HandleListViewMenuKeystroke)
        // =====================================================================

        private bool IsListFocused()
        {
            if (FocusManager?.GetFocusedElement() is not Visual focused) return false;
            return ReferenceEquals(focused, TableView.RowsControl) || TableView.RowsControl.IsVisualAncestorOf(focused);
        }

        private void OnMainKeyDown(object? sender, KeyEventArgs e)
        {
            var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);

            var focused = FocusManager?.GetFocusedElement();
            var editingText = focused is TextBox || focused is NumericUpDown || focused is ComboBox;

            // Global shortcuts
            if ((e.Key == Key.F5 && !ctrl && !alt) || (editingText && e.Key == Key.F5))
            {
                ReloadUninstallers();
                e.Handled = true;
                return;
            }

            if (ctrl && !alt && e.Key == Key.O)
            {
                OnOpenUninstallListClick(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            if ((ctrl && !alt && e.Key == Key.F) || (e.Key == Key.F3 && !ctrl && !alt))
            {
                OnSearchMenuClick(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            if (ctrl && !alt && e.Key == Key.P && !editingText)
            {
                _ = SettingsWindow.ShowDialogAsync(this, SettingsTab.General);
                e.Handled = true;
                return;
            }

            if (editingText) return;
            if (e.Key == Key.F2 && !ctrl && !alt)
            {
                OnRenameClick(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            if (!IsListFocused()) return;

            switch (e.Key)
            {
                case Key.Delete:
                    if (ctrl && shift)
                        OnManualUninstallClick(this, new RoutedEventArgs());
                    else
                        _ = RunUninstallAsync(ctrl);
                    e.Handled = true;
                    break;
                case Key.Enter when !ctrl && !alt:
                    _ = OpenPropertiesAsync();
                    e.Handled = true;
                    break;
                case Key.C when ctrl && !shift && !alt:
                    OnClipboardCopyFullInfoClick(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.B when ctrl && !shift && !alt:
                    OnCreateRegistryBackupClick(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.R when ctrl && !shift && !alt:
                    OnOpenInRegeditClick(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.Apps:
                    if (SelectedCount > 0)
                        ListContextMenu.Open(TableView.RowsControl);
                    e.Handled = true;
                    break;
                default:
                    if (!ctrl && !alt && e.Key >= Key.A && e.Key <= Key.Z)
                    {
                        SelectRowByKeystroke(e.Key);
                        e.Handled = true;
                    }
                    break;
            }
        }

        private void SelectRowByKeystroke(Key key)
        {
            var letter = key.ToString();
            if (string.IsNullOrEmpty(letter) || letter.Length != 1) return;
            var match = _filteredRows.FirstOrDefault(x => x.DisplayName.StartsWith(letter, StringComparison.InvariantCultureIgnoreCase));
            if (match == null) return;
            ChangeSelection(new[] { match });
            TableView.ScrollToRow(match);
        }

        // =====================================================================
        // Startup / shutdown
        // =====================================================================

        private void OnMainOpened(object? sender, EventArgs e)
        {
            SetVisibleForUninstall(true);
            if (_settings.MiscUserRatings)
                RatingService.Instance.InitializeRatings();
            _ = InitiateListRefreshAsync();

            // Check for updates in the background after the first list refresh (lets the user disable it first on first run).
            UpdateService.Setup();
            if (!_settings.MiscFirstRun)
            {
                UpdateService.AutoUpdate(() => _firstRefreshDone,
                    version => Dispatcher.UIThread.Post(() => _ = UpdateService.AskAndBeginUpdateAsync(version, this)));
            }
        }

        private void OnMainClosing(object? sender, WindowClosingEventArgs e)
        {
            if (_allowClose) return;
            if (_settings.MiscFirstRun || !WindowsTools.IsNetworkAvailable()) return;
            if (e.CloseReason != WindowCloseReason.WindowClosing) return;

            if (!_settings.MiscFeedbackNagNeverShow)
            {
                if (!_settings.MiscFeedbackNagShown &&
                    DateTime.Now - Process.GetCurrentProcess().StartTime > TimeSpan.FromMinutes(3))
                {
                    // Show the feedback nag before closing (same as original MainWindow_FormClosing).
                    e.Cancel = true;
                    _ = ShowFeedbackAndCloseAsync();
                    return;
                }

                // Show the nag every other time
                _settings.MiscFeedbackNagShown = !_settings.MiscFeedbackNagShown;
            }
        }

        private async Task ShowFeedbackAndCloseAsync()
        {
            try
            {
                await FeedbackBox.ShowFeedbackBoxAsync(this, true);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            _allowClose = true;
            Close();
        }

        private void OnMainClosed(object? sender, EventArgs e)
        {
            _disposed = true;
            try
            {
                SaveWindowPlacement();
                SaveColumnState();
                RefreshTitleBar();

                // Persist window/settings state
                _binder.RemoveHandlers(this);
                _settings.Save();

                SystemRestoreService.CancelSysRestore();

                try
                {
                    if (_settings.CacheCertificates)
                        CertificateCache.SaveCertificateCache();
                    else
                        CertificateCache.ClearChache();

                    if (!_settings.CacheAppInfo)
                        File.Delete(UninstallToolsGlobalConfig.AppInfoCachePath);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(@"Failed to save/clear cache: " + ex);
                }

                _postProcesser?.Dispose();
                RatingService.Instance.RatingsUpdated -= OnRatingsUpdated;

                // Send usage statistics (or remove stored data) on a background thread, same as original UsageTrackerSendData
                new Thread(UsageTrackerSendData) { IsBackground = true }.Start();
                RatingService.Instance.ProcessGatheredRatings();
            }
            catch (Exception exception)
            {
                // Eat non-critical exceptions to let the app close in peace
                Console.WriteLine(exception);
            }
        }

        private void UsageTrackerSendData()
        {
            if (_settings.MiscSendStatistics)
            {
                try
                {
                    UsageManager.FinishCollectingData();
                    if (Program.EnableDebug || !WindowsTools.IsNetworkAvailable()) return;
                    var count = UsageManager.AppLaunchCount;
                    // Reduce frequency of the uploads
                    if (count != 2 && (count <= 0 || count % 5 != 0)) return;
                    UsageManager.SendUsageData();
                }
                catch
                {
                    // Ignore, will try again next time
                }
            }
            else
            {
                UsageManager.RemoveStoredData();
            }
        }

        private void LoadWindowPlacement()
        {
            try
            {
                var size = _settings.WindowSize;
                if (size.Width >= MinWidth && size.Height >= MinHeight)
                {
                    Width = Math.Min(size.Width, 6000);
                    Height = Math.Min(size.Height, 4000);
                }

                // Keep the window inside the current screen (important on smaller / high-DPI displays).
                var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
                if (screen != null)
                {
                    var scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
                    var maxWidth = Math.Max(MinWidth, screen.WorkingArea.Width / scale - 24);
                    var maxHeight = Math.Max(MinHeight, screen.WorkingArea.Height / scale - 24);
                    Width = Math.Min(Width, maxWidth);
                    Height = Math.Min(Height, maxHeight);
                }

                var position = _settings.WindowPosition;
                if (position.X != 0 || position.Y != 0)
                {
                    if (screen != null)
                    {
                        var wa = screen.WorkingArea;
                        // Only restore if the saved position is still at least partially on a screen
                        if (position.X + 200 > wa.X && position.X < wa.X + wa.Width &&
                            position.Y + 100 > wa.Y && position.Y < wa.Y + wa.Height)
                        {
                            WindowStartupLocation = WindowStartupLocation.Manual;
                            Position = new PixelPoint(position.X, position.Y);
                        }
                    }
                }

                if (_settings.WindowState == System.Windows.Forms.FormWindowState.Maximized)
                    WindowState = WindowState.Maximized;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        private void SaveWindowPlacement()
        {
            try
            {
                var state = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
                var size = state == WindowState.Maximized && _lastNormalSize.Width >= MinWidth
                    ? _lastNormalSize
                    : new Size(Math.Max(MinWidth, Width), Math.Max(MinHeight, Height));
                _settings.WindowSize = new System.Drawing.Size((int)Math.Round(size.Width), (int)Math.Round(size.Height));

                if (state == WindowState.Normal)
                    _settings.WindowPosition = new System.Drawing.Point(Position.X, Position.Y);
                _settings.WindowState = state == WindowState.Maximized
                    ? System.Windows.Forms.FormWindowState.Maximized
                    : System.Windows.Forms.FormWindowState.Normal;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        private Size _lastNormalSize = new(1440, 860);

        // =====================================================================
        // Settings subscriptions
        // =====================================================================

        private void SubscribeToSettings()
        {
            // --- Basic scan / app info settings passed to UninstallTools (SetupBasicSettingBindings in original)
            _binder.Subscribe((_, y) =>
            {
                var paths = (y.NewValue ?? string.Empty).SplitNewlines(StringSplitOptions.RemoveEmptyEntries);
                UninstallToolsGlobalConfig.CustomProgramFiles = paths.Select(path => path.Trim().Trim('"').Trim()).ToArray();
            }, x => x.FoldersCustomProgramDirs, this);
            _binder.Subscribe((_, _) => RefreshList(), x => x.AdvancedHighlightSpecial, this);
            _binder.Subscribe((_, _) => OnApplicationListVisibleItemsChanged(), x => x.AdvancedTestCertificates, this);
            _binder.Subscribe((_, _) => OnApplicationListVisibleItemsChanged(), x => x.AdvancedTestInvalid, this);
            _binder.Subscribe((_, _) => OnApplicationListVisibleItemsChanged(), x => x.AdvancedHighlightSpecial, this);
            _binder.Subscribe((_, _) => OnApplicationListVisibleItemsChanged(), x => x.FilterShowStoreApps, this);
            _binder.Subscribe((_, _) => OnApplicationListVisibleItemsChanged(), x => x.FilterShowWinFeatures, this);
            _binder.Subscribe((_, _) => OnApplicationListVisibleItemsChanged(), x => x.AdvancedDisplayOrphans, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanSteam = y.NewValue, x => x.ScanSteam, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanStoreApps = y.NewValue, x => x.ScanStoreApps, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanWinFeatures = y.NewValue, x => x.ScanWinFeatures, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanWinUpdates = y.NewValue, x => x.ScanWinUpdates, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanDrives = y.NewValue, x => x.ScanDrives, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanRegistry = y.NewValue, x => x.ScanRegistry, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanPreDefined = y.NewValue, x => x.ScanPreDefined, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanChocolatey = y.NewValue, x => x.ScanChocolatey, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanOculus = y.NewValue, x => x.ScanOculus, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.ScanScoop = y.NewValue, x => x.ScanScoop, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.AutoDetectCustomProgramFiles = y.NewValue, x => x.FoldersAutoDetect, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.AutoDetectScanRemovable = y.NewValue, x => x.FoldersScanRemovable, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.QuietAutomatization = y.NewValue, x => x.QuietAutomatization, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.QuietAutomatizationKillStuck = y.NewValue, x => x.QuietAutomatizationKillStuck, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.UseQuietUninstallDaemon = y.NewValue, x => x.QuietUseDaemon, this);
            _binder.Subscribe((_, y) => UninstallToolsGlobalConfig.EnableAppInfoCache = y.NewValue, x => x.CacheAppInfo, this);
            _binder.Subscribe((_, _) => RefreshList(), x => x.MiscColorblind, this);

            // --- View options
            _binder.Subscribe((_, _) => { ApplyViewOptions(); UpdateMenuChecks(); }, x => x.ToolbarsShowToolbar, this);
            _binder.Subscribe((_, _) => { RefreshSidebarVisibility(); UpdateMenuChecks(); }, x => x.ToolbarsShowSettings, this);
            _binder.Subscribe((_, _) => { ApplyViewOptions(); UpdateMenuChecks(); }, x => x.ToolbarsShowStatusbar, this);
            _binder.Subscribe((_, _) => { UpdateLegendAvailability(); UpdateMenuChecks(); }, x => x.UninstallerListShowLegend, this);
            _binder.Subscribe((_, _) => { ApplyViewOptions(); UpdateMenuChecks(); }, x => x.ShowTreeMap, this);
            _binder.Subscribe((_, _) => UpdateMenuChecks(), x => x.WindowUseSystemTheme, this);

            // --- List display modes
            _binder.Subscribe((_, _) =>
            {
                if (_disposed) return;
                ApplyColumnsToRows(rebuildRows: true);
                UpdateFilterAndView();
                RefreshSelectionState();
            }, x => x.UninstallerListUseCheckboxes, this);
            _binder.Subscribe((_, _) =>
            {
                if (_disposed) return;
                UpdateFilterAndView();
            }, x => x.UninstallerListUseGroups, this);

            // --- Filters
            foreach (var _ in new[] { 0 })
            {
                _binder.Subscribe((_, _) => RefreshList(), x => x.FilterHideMicrosoft, this);
                _binder.Subscribe((_, _) => RefreshList(), x => x.FilterShowUpdates, this);
                _binder.Subscribe((_, _) => RefreshList(), x => x.FilterShowSystemComponents, this);
                _binder.Subscribe((_, _) => RefreshList(), x => x.FilterShowProtected, this);
                _binder.Subscribe((_, _) => RefreshList(), x => x.FilterShowStoreApps, this);
                _binder.Subscribe((_, _) => RefreshList(), x => x.FilterShowWinFeatures, this);
                _binder.Subscribe((_, _) => RefreshList(), x => x.FilterShowTweaks, this);
                _binder.Subscribe((_, _) => RefreshList(), x => x.AdvancedDisplayOrphans, this);
            }

            // --- Certificates / ratings
            _binder.Subscribe((_, y) => OnTestCertificatesChanged(y.NewValue), x => x.AdvancedTestCertificates, this);
            _binder.Subscribe((_, y) =>
            {
                if (_disposed) return;
                var ratingColumn = _columns.First(x => x.Id == ColumnId.Rating);
                if (ratingColumn.Visible != y.NewValue)
                {
                    ratingColumn.Visible = y.NewValue;
                    ApplyColumnsToRows(rebuildRows: true);
                }
                UpdateFilterAndView();
                if (y.NewValue)
                    RatingService.Instance.InitializeRatings();
            }, x => x.MiscUserRatings, this);

            // --- Misc
            _binder.Subscribe((_, _) => RefreshList(), x => x.AdvancedTestInvalid, this);
        }

        // =====================================================================
        // View options (toolbar / sidebar / statusbar / treemap / legend)
        // =====================================================================

        private void ApplyViewOptions()
        {
            ToolbarBorder.IsVisible = _settings.ToolbarsShowToolbar;
            StatusBar.IsVisible = _settings.ToolbarsShowStatusbar;
            TreeMapPanel.IsVisible = _settings.ShowTreeMap;
            if (_settings.ShowTreeMap) UpdateTreemapFromFiltered();
            RefreshSidebarVisibility();
            UpdateLegendAvailability();
            UpdateMenuChecks();
        }

        private bool IsAdvancedFilteringEnabled => ListEditor.CurrentList != null;

        private void RefreshSidebarVisibility()
        {
            var advanced = IsAdvancedFilteringEnabled;
            BasicSidebarPanel.IsVisible = !advanced;
            ListEditor.IsVisible = advanced;
            Sidebar.IsVisible = advanced || _settings.ToolbarsShowSettings;
            UpdateLegendAvailability();
            RefreshTitleBar();
        }

        private void UpdateLegendAvailability()
        {
            var force = IsAdvancedFilteringEnabled;
            var certificates = force || _settings.AdvancedTestCertificates;
            var invalid = (force || _settings.AdvancedTestInvalid) && (force || _anyInvalid);
            var storeApp = (force || _settings.FilterShowStoreApps) && (force || _anyStoreApps) && _settings.AdvancedHighlightSpecial;
            var orphaned = (force || _settings.AdvancedDisplayOrphans) && (force || _anyOrphans) && _settings.AdvancedHighlightSpecial;
            var winFeature = (force || _settings.FilterShowWinFeatures) && (force || _anyWinFeatures) && _settings.AdvancedHighlightSpecial;

            // Both legend hosts show the same entries and the (color-blind aware) chip colors.
            var anyChip = SidebarLegend.UpdateLegend(certificates, invalid, storeApp, orphaned, winFeature);
            FloatingLegend.UpdateLegend(certificates, invalid, storeApp, orphaned, winFeature);

            var show = _settings.UninstallerListShowLegend && anyChip;
            // Sidebar visible: the legend sits below the filter options. Sidebar hidden: compact draggable overlay over the list.
            SidebarLegend.IsVisible = show && Sidebar.IsVisible;
            var showFloating = show && !Sidebar.IsVisible;
            if (showFloating && !FloatingLegend.IsVisible)
                PositionFloatingLegend(forceDefault: !_floatingLegendPosition.HasValue);
            FloatingLegend.IsVisible = showFloating;
        }

        // --- Floating legend position / dragging -------------------------------------------------

        private void PositionFloatingLegend(bool forceDefault)
        {
            var canvas = FloatingLegendCanvas.Bounds;
            var legendSize = FloatingLegend.Bounds.Size;
            if (legendSize.Width < 10 || legendSize.Height < 10)
                legendSize = FloatingLegend.DesiredSize;
            if (canvas.Width < 60 || canvas.Height < 40 || legendSize.Width < 10 || legendSize.Height < 10) return;

            var maxX = Math.Max(0, canvas.Width - legendSize.Width);
            var maxY = Math.Max(0, canvas.Height - legendSize.Height);
            if (forceDefault || !_floatingLegendPosition.HasValue)
                _floatingLegendPosition = new Point(maxX - 16, maxY - 12);

            var position = _floatingLegendPosition.Value;
            position = new Point(Math.Clamp(position.X, 0, maxX), Math.Clamp(position.Y, 0, maxY));
            _floatingLegendPosition = position;
            Canvas.SetLeft(FloatingLegend, position.X);
            Canvas.SetTop(FloatingLegend, position.Y);
        }

        private void OnFloatingLegendPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(FloatingLegend).Properties.IsLeftButtonPressed) return;
            var position = e.GetPosition(FloatingLegendCanvas);
            var left = Canvas.GetLeft(FloatingLegend);
            var top = Canvas.GetTop(FloatingLegend);
            if (double.IsNaN(left)) left = 0;
            if (double.IsNaN(top)) top = 0;
            _legendDragOffset = new Point(position.X - left, position.Y - top);
            _draggingLegend = true;
            e.Pointer.Capture(FloatingLegend);
            e.Handled = true;
        }

        private void OnFloatingLegendPointerMoved(object? sender, PointerEventArgs e)
        {
            if (!_draggingLegend) return;
            var canvas = FloatingLegendCanvas.Bounds;
            var size = FloatingLegend.Bounds;
            var position = e.GetPosition(FloatingLegendCanvas);
            var x = Math.Clamp(position.X - _legendDragOffset.X, 0, Math.Max(0, canvas.Width - size.Width));
            var y = Math.Clamp(position.Y - _legendDragOffset.Y, 0, Math.Max(0, canvas.Height - size.Height));
            _floatingLegendPosition = new Point(x, y);
            Canvas.SetLeft(FloatingLegend, x);
            Canvas.SetTop(FloatingLegend, y);
        }

        private void OnFloatingLegendPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (!_draggingLegend) return;
            _draggingLegend = false;
            e.Pointer.Capture(null);
        }

        private void UpdateMenuChecks()
        {
            if (!IsInitialized) return;
            ShowLegendMenuItem.IsChecked = _settings.UninstallerListShowLegend;
            ShowToolbarMenuItem.IsChecked = _settings.ToolbarsShowToolbar;
            ShowTreemapMenuItem.IsChecked = _settings.ShowTreeMap;
            ShowSettingsSidebarMenuItem.IsChecked = _settings.ToolbarsShowSettings;
            ShowStatusbarMenuItem.IsChecked = _settings.ToolbarsShowStatusbar;
            UseSystemThemeMenuItem.IsChecked = _settings.WindowUseSystemTheme;
        }

        private void OnToggleViewSettingClick(object? sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem item || item.Tag is not string tag) return;
            var value = item.IsChecked;
            switch (tag)
            {
                case "UninstallerListShowLegend":
                    _settings.UninstallerListShowLegend = value;
                    break;
                case "ToolbarsShowToolbar":
                    _settings.ToolbarsShowToolbar = value;
                    break;
                case "ShowTreeMap":
                    _settings.ShowTreeMap = value;
                    break;
                case "ToolbarsShowSettings":
                    _settings.ToolbarsShowSettings = value;
                    break;
                case "ToolbarsShowStatusbar":
                    _settings.ToolbarsShowStatusbar = value;
                    break;
                case "WindowUseSystemTheme":
                    _settings.WindowUseSystemTheme = value;
                    break;
            }
        }

        private void OnViewMenuOpened(object? sender, RoutedEventArgs e)
        {
            UpdateMenuChecks();
        }

        private void OnCloseLegendClick(object? sender, EventArgs e)
        {
            _settings.UninstallerListShowLegend = false;
        }

        private void OnCloseTreeMapClick(object? sender, RoutedEventArgs e)
        {
            _settings.ShowTreeMap = false;
        }

        private void OnAutoResizeColumnsClick(object? sender, RoutedEventArgs e)
        {
            foreach (var column in _columns)
                column.Width = column.DefaultWidth;
            SaveColumnState();
        }

        private void RefreshTitleBar()
        {
            var result = _mainTitleBarText;
            if (IsAdvancedFilteringEnabled &&
                (!string.IsNullOrEmpty(ListEditor.CurrentListFileName) || ListEditor.UnsavedChanges))
            {
                var changedDot = ListEditor.UnsavedChanges ? "*" : string.Empty;
                result = string.Format(CultureInfo.CurrentCulture, "{0} [{1}{2}]",
                    result, ListEditor.CurrentListFileName ?? string.Empty, changedDot);
            }

            Title = result;
        }

        // =====================================================================
        // Column state / header / sorting
        // =====================================================================

        private void LoadColumnState()
        {
            try
            {
                var json = _settings.UninstallerListViewState;
                if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("{")) return;
                var state = JsonSerializer.Deserialize<ColumnStateFile>(json);
                if (state?.Columns == null || state.Columns.Count == 0) return;
                foreach (var item in state.Columns)
                {
                    var column = _columns.FirstOrDefault(x => x.Id == item.Id);
                    if (column == null) continue;
                    column.Width = Math.Max(40, item.Width);
                    column.Visible = item.Visible || !column.IsHideable;
                }

                var ordered = new List<ColumnDefinition>();
                foreach (var item in state.Columns.OrderBy(x => x.Order))
                {
                    var column = _columns.FirstOrDefault(x => x.Id == item.Id);
                    if (column != null && !ordered.Contains(column)) ordered.Add(column);
                }

                ordered.AddRange(_columns.Where(x => !ordered.Contains(x)).OrderBy(x => Array.IndexOf(OriginalColumnOrder, x.Id)));
                _columns.Clear();
                _columns.AddRange(ordered);
            }
            catch (Exception ex)
            {
                Console.WriteLine(@"Failed to load column state: " + ex);
            }

            // DisplayName column must never be hidden; rating follows the MiscUserRatings setting at first start.
            _columns.First(x => x.Id == ColumnId.DisplayName).Visible = true;
        }

        private void SaveColumnState()
        {
            try
            {
                var state = new ColumnStateFile
                {
                    Columns = _columns.Select((c, i) => new ColumnStateItem
                    {
                        Id = c.Id,
                        Width = c.Width,
                        Visible = c.Visible,
                        Order = i
                    }).ToList()
                };
                _settings.UninstallerListViewState = JsonSerializer.Serialize(state);
            }
            catch (Exception ex)
            {
                Console.WriteLine(@"Failed to save column state: " + ex);
            }
        }

        private ColumnId LoadSortColumn()
        {
            try
            {
                var index = _settings.UninstallerListSortColumn;
                if (index >= 0 && index < OriginalColumnOrder.Length)
                {
                    _sortAscending = _settings.UninstallerListSortOrder != System.Windows.Forms.SortOrder.Descending;
                    return OriginalColumnOrder[index];
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            return ColumnId.DisplayName;
        }

        private void SaveSortState()
        {
            try
            {
                _settings.UninstallerListSortColumn = Math.Max(0, Array.IndexOf(OriginalColumnOrder, _sortColumn));
                _settings.UninstallerListSortOrder = _sortAscending
                    ? System.Windows.Forms.SortOrder.Ascending
                    : System.Windows.Forms.SortOrder.Descending;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        private void UpdateSortGlyphs()
        {
            foreach (var column in _columns)
            {
                if (column.Id == _sortColumn)
                    column.SortGlyph = _sortAscending ? "▲" : "▼";
                else
                    column.SortGlyph = string.Empty;
            }
        }

        private void OnSortRequested(object? sender, ColumnDefinition column)
        {
            if (_sortColumn == column.Id)
                _sortAscending = !_sortAscending;
            else
            {
                _sortColumn = column.Id;
                _sortAscending = true;
            }

            SaveSortState();
            UpdateSortGlyphs();
            UpdateFilterAndView();
        }

        private async void OnHeaderMenuRequested(object? sender, UninstallerTableView.HeaderMenuEventArgs e)
        {
            var column = e.Column;
            var menu = new ContextMenu();
            var items = new List<Control>();

            var moveLeft = new MenuItem { Header = "Move column left", IsEnabled = _columns.IndexOf(column) > 0 };
            moveLeft.Click += (_, _) => MoveColumn(column, -1);
            items.Add(moveLeft);

            var moveRight = new MenuItem { Header = "Move column right", IsEnabled = _columns.IndexOf(column) < _columns.Count - 1 };
            moveRight.Click += (_, _) => MoveColumn(column, 1);
            items.Add(moveRight);

            items.Add(new Separator());
            items.Add(new MenuItem { Header = "Visible columns", IsEnabled = false });
            foreach (var c in _columns)
            {
                if (!c.IsHideable) continue;
                var columnRef = c;
                var toggle = new MenuItem
                {
                    Header = columnRef.Header,
                    ToggleType = MenuItemToggleType.CheckBox,
                    IsChecked = columnRef.Visible
                };
                toggle.Click += (_, _) =>
                {
                    columnRef.Visible = toggle.IsChecked;
                    ApplyColumnsToRows(rebuildRows: true);
                    SaveColumnState();
                };
                items.Add(toggle);
            }

            items.Add(new Separator());
            var autoSize = new MenuItem { Header = "Auto-resize all columns" };
            autoSize.Click += (_, _) => OnAutoResizeColumnsClick(this, new RoutedEventArgs());
            items.Add(autoSize);

            menu.Items.Clear();
            foreach (var menuItem in items)
                menu.Items.Add(menuItem);
            menu.Open(e.Target);
            await Task.CompletedTask;
        }

        private void MoveColumn(ColumnDefinition column, int delta)
        {
            var index = _columns.IndexOf(column);
            var newIndex = index + delta;
            if (newIndex < 0 || newIndex >= _columns.Count || index < 0) return;
            _columns.RemoveAt(index);
            _columns.Insert(newIndex, column);
            ApplyColumnsToRows(rebuildRows: true);
            SaveColumnState();
        }

        /// <summary>Applies visible columns to the table header and rebuilds all row cells.</summary>
        private void ApplyColumnsToRows(bool rebuildRows)
        {
            var visible = _columns.Where(x => x.Visible).ToList();
            if (visible.Count == 0)
                visible.Add(_columns.First(x => x.Id == ColumnId.DisplayName));
            UpdateSortGlyphs();
            TableView.SetColumns(visible);
            foreach (var row in _allRows)
                row.RebuildCells(visible);
        }

        // =====================================================================
        // Search / filtering / sorting / grouping / display list
        // =====================================================================

        private void OnSearchConditionChanged(object? sender, EventArgs e)
        {
            if (IsAdvancedFilteringEnabled || _settingsBatchDepth > 0) return;
            _filterThrottlePending = true;
            _filterThrottle.Stop();
            _filterThrottle.Start();
        }

        /// <summary>
        ///     Groups multiple setting changes (quick filter presets) so dependent handlers run and the list refreshes
        ///     only once after all values are updated.
        /// </summary>
        private void BatchSettingsUpdate(Action action)
        {
            _settingsBatchDepth++;
            try
            {
                action();
            }
            finally
            {
                _settingsBatchDepth--;
            }

            if (_settingsBatchDepth == 0)
                RefreshList();
        }

        private void RefreshList()
        {
            if (_disposed || _settingsBatchDepth > 0) return;
            // Called after filter / highlighting / color-blind settings changed: refresh row colors and cell values too.
            foreach (var row in _allRows)
                row.RefreshVisuals();
            UpdateFilterAndView();
        }

        private void OnApplicationListVisibleItemsChanged()
        {
            UpdateLegendAvailability();
        }

        private void UpdateListView()
        {
            UpdateLegendAvailability();
            UpdateFilterAndView();
        }

        private IEnumerable<Filter> GenerateEquivalentFilter()
        {
            var results = new List<Filter>();
            if (string.IsNullOrEmpty(_searchCondition.FilterText))
                results.Add(new Filter("Include all", false, new FilterCondition("!", ComparisonMethod.Equals,
                    nameof(ApplicationUninstallerEntry.IsOrphaned)) { InvertResults = true }));
            else
                results.Add(new Filter(_searchCondition.FilterText, false, (FilterCondition)_searchCondition.Clone()));

            if (_settings.FilterHideMicrosoft)
                results.Add(new Filter("Published by Microsoft", true, new FilterCondition("Microsoft",
                    ComparisonMethod.Contains, nameof(ApplicationUninstallerEntry.Publisher))));
            if (!_settings.FilterShowStoreApps)
                results.Add(new Filter("Store Apps", true, new FilterCondition(nameof(UninstallerType.StoreApp),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind))));
            if (!_settings.FilterShowWinFeatures)
                results.Add(new Filter("Windows Features", true, new FilterCondition(nameof(UninstallerType.WindowsFeature),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind))));
            if (!_settings.AdvancedDisplayOrphans)
                results.Add(new Filter("Orphaned apps", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsOrphaned))));
            if (!_settings.FilterShowProtected)
                results.Add(new Filter("Protected apps", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsProtected))));
            if (!_settings.FilterShowSystemComponents)
                results.Add(new Filter("System Components", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.SystemComponent))));
            if (!_settings.FilterShowUpdates)
                results.Add(new Filter("Updates", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsUpdate))));
            if (!_settings.FilterShowTweaks)
                results.Add(new Filter("Tweaks", true, new FilterCondition(true.ToString(),
                    ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsScriptTweak))));
            return results;
        }

        private bool MatchesFilter(ApplicationUninstallerEntry entry)
        {
            var advanced = ListEditor.CurrentList;
            if (advanced != null)
            {
                try
                {
                    return advanced.TestEntry(entry) == true;
                }
                catch
                {
                    return false;
                }
            }

            if (_settings.FilterHideMicrosoft && !string.IsNullOrEmpty(entry.Publisher) && entry.Publisher.Contains("Microsoft"))
                return false;
            if (!_settings.FilterShowStoreApps && entry.UninstallerKind == UninstallerType.StoreApp)
                return false;
            if (!_settings.FilterShowWinFeatures && entry.UninstallerKind == UninstallerType.WindowsFeature)
                return false;
            if (!_settings.AdvancedDisplayOrphans && entry.IsOrphaned) return false;
            if (!_settings.FilterShowProtected && entry.IsProtected) return false;
            if (!_settings.FilterShowSystemComponents && entry.SystemComponent) return false;
            if (!_settings.FilterShowUpdates && entry.IsUpdate) return false;
            if (!_settings.FilterShowTweaks && entry.IsScriptTweak) return false;
            if (string.IsNullOrEmpty(_searchCondition.FilterText)) return true;

            try
            {
                return _searchCondition.TestEntry(entry) == true;
            }
            catch
            {
                return false;
            }
        }

        private void UpdateFilterAndView()
        {
            if (_disposed) return;
            _filterGeneration++;

            _filteredRows = _allRows.Where(r => MatchesFilter(r.Entry)).ToList();

            var column = _columns.FirstOrDefault(c => c.Id == _sortColumn) ?? _columns[0];
            var compare = column.Compare ?? ((_, _) => 0);
            var direction = _sortAscending ? 1 : -1;
            Comparison<ApplicationUninstallerEntry> comparer = (a, b) =>
            {
                var result = compare(a, b) * direction;
                if (result == 0) result = StringComparer.CurrentCultureIgnoreCase.Compare(a.DisplayName ?? string.Empty, b.DisplayName ?? string.Empty);
                if (result == 0) result = StringComparer.OrdinalIgnoreCase.Compare(a.RegistryKeyName ?? string.Empty, b.RegistryKeyName ?? string.Empty);
                return result;
            };

            var sorted = _filteredRows.Select(r => r.Entry).ToList();
            sorted.Sort(comparer);
            var sortedRows = sorted.Select(e => _allRows.First(r => ReferenceEquals(r.Entry, e))).ToList();

            var display = new List<object>();
            if (_settings.UninstallerListUseGroups)
            {
                string KeyOf(ApplicationUninstallerEntry e) => column.GroupKey != null ? column.GroupKey(e) ?? string.Empty : string.Empty;
                string TitleOf(string key) => column.GroupTitle != null ? column.GroupTitle(key) : key;

                var grouped = sortedRows.GroupBy(r => KeyOf(r.Entry)).ToList();
                grouped.Sort((a, b) =>
                {
                    var titleA = TitleOf(a.Key);
                    var titleB = TitleOf(b.Key);
                    // Empty/whitespace groups last
                    if (string.IsNullOrWhiteSpace(titleA) != string.IsNullOrWhiteSpace(titleB))
                        return string.IsNullOrWhiteSpace(titleA) ? 1 : -1;
                    return StringComparer.CurrentCultureIgnoreCase.Compare(titleA, titleB);
                });
                foreach (var group in grouped)
                {
                    display.Add(new GroupHeader(TitleOf(group.Key), group.Count()));
                    display.AddRange(group);
                }
            }
            else
            {
                display.AddRange(sortedRows);
            }

            TableView.SetDisplayItems(display);

            var anyUninstallers = _allRows.Count > 0;
            TableView.SetEmptyMessage(anyUninstallers && _filteredRows.Count == 0 && _firstRefreshDone
                ? Localisable.SearchNothingFoundMessage
                : null);

            RefreshTotals();
            UpdateLegendAvailability();
            RefreshTreemap();
            RefreshSelectionState();

            // Start post-processing (certificate / missing info) for newly visible entries, same as the original AfterFiltering handler.
            if (_firstRefreshDone && _filteredRows.Count > 0)
                _postProcesser?.StartProcessingThread(_filteredRows.Select(r => r.Entry));
        }

        private void RefreshTotals()
        {
            var totalSize = _filteredRows.Select(x => x.Entry.EstimatedSize).DefaultIfEmpty(FileSize.Empty)
                .Aggregate((a, b) => a + b);
            TotalText.Text = string.Format(CultureInfo.CurrentCulture, Localisable.MainWindow_Statusbar_Total,
                _filteredRows.Count, totalSize);
        }

        private void OnPostProcessRefresh(IList objects)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed) return;
                var changed = objects.OfType<ApplicationUninstallerEntry>().ToList();
                if (changed.Count == 0) return;
                var set = new HashSet<ApplicationUninstallerEntry>(changed);
                foreach (var row in _allRows)
                {
                    if (set.Contains(row.Entry))
                        row.RefreshVisuals();
                }

                if (_columns.Any(c => c.Id == ColumnId.Certificate && c.Visible))
                    RefreshTreemap();
                UpdateSelectionStatus();
            });
        }

        private void OnPostProcessProgress(object? sender, CountingUpdateEventArgs y)
        {
            if (y.Value == y.Maximum)
            {
                Dispatcher.UIThread.Post(() => UpdateStatusText(string.Empty));
            }
            else if (y.Maximum % 15 == 0)
            {
                try
                {
                    var result = string.Format(CultureInfo.CurrentCulture, Localisable.MainWindow_Statusbar_ProcessingUninstallers, y.Maximum);
                    Dispatcher.UIThread.Post(() => StatusText.Text = result);
                }
                catch (FormatException ex)
                {
                    Console.WriteLine(ex);
                }
            }
        }

        private void OnTestCertificatesChanged(bool newValue)
        {
            var certificateColumn = _columns.First(x => x.Id == ColumnId.Certificate);
            certificateColumn.Visible = newValue;
            ApplyColumnsToRows(rebuildRows: true);
            SaveColumnState();
            UpdateFilterAndView();
            if (!_firstRefreshDone || _postProcesser == null) return;
            if (newValue)
                _postProcesser.StartProcessingThread(_filteredRows.Select(r => r.Entry));
            else
            {
                _postProcesser.StopProcessingThread();
                foreach (var row in _allRows.Where(r => r.Entry.IsCertificateValid(true).HasValue))
                    row.RefreshVisuals();
            }
        }

        private void OnRatingsUpdated(object? sender, EventArgs e)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed) return;
                var ratingVisible = _columns.Any(c => c.Id == ColumnId.Rating && c.Visible);
                if (!ratingVisible) return;
                foreach (var row in _allRows)
                    row.RefreshVisuals();
            });
        }

        // =====================================================================
        // List refresh
        // =====================================================================

        private void OnReloadClick(object? sender, RoutedEventArgs e)
        {
            ReloadUninstallers();
        }

        private void ReloadUninstallers()
        {
            _ = InitiateListRefreshAsync();
        }

        private void InitiateListRefresh()
        {
            if (_disposed) return;
            if (_listLoading)
            {
                _refreshRequestedWhileLoading = true;
                return;
            }

            _ = InitiateListRefreshAsync();
        }

        private async Task InitiateListRefreshAsync()
        {
            if (_listLoading || _disposed) return;
            _listLoading = true;
            _refreshRequestedWhileLoading = false;
            LockApplication(true);

            List<ApplicationUninstallerEntry>? entries = null;
            Action<LoadingController> loadWork = controller =>
            {
                controller.SetSubProgressVisible(true);
                var progressMax = 0;
                var found = ApplicationUninstallerFactory.GetUninstallerEntries(x =>
                {
                    progressMax = x.TotalCount + 1;
                    controller.SetMaximum(progressMax);
                    controller.SetProgress(x.CurrentCount, x.Message);
                    var inner = x.Inner;
                    if (inner != null)
                    {
                        controller.SetSubMaximum(inner.TotalCount);
                        controller.SetSubProgress(inner.CurrentCount, inner.Message);
                    }
                    else
                    {
                        controller.SetSubMaximum(-1);
                        controller.SetSubProgress(0, string.Empty);
                    }

                    if (controller.Abort)
                        throw new OperationCanceledException();
                });
                controller.SetProgress(progressMax, Localisable.Progress_Finishing, true);
                controller.SetSubMaximum(2);
                controller.SetSubProgress(0, string.Empty);
                if (!string.IsNullOrEmpty(Program.InstalledRegistryKeyName))
                    found.RemoveAll(x => PathTools.PathsEqual(x.RegistryKeyName, Program.InstalledRegistryKeyName));
                entries = found.ToList();
                controller.SetSubProgress(1, Localisable.Progress_Finishing_Icons);
                try
                {
                    IconService.UpdateIconList(found);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(@"Failed to extract icons: " + ex);
                }

                controller.SetSubProgressVisible(false);
            };
            var error = await LoadingDialog.ShowDialogAsync(this, Localisable.LoadingDialogTitlePopulatingList, loadWork);
            if (error != null)
            {
                _listLoading = false;
                LockApplication(false);
                if (error is not OperationCanceledException)
                    await MessageBoxes.GenericErrorAsync(this, error);
                return;
            }

            var allEntries = entries ?? new List<ApplicationUninstallerEntry>();
            _allRows.Clear();
            foreach (var entry in allEntries)
            {
                var row = new UninstallerRow(entry);
                row.CheckedChanged += OnRowCheckedChanged;
                _allRows.Add(row);
            }

            ApplyColumnsToRows(rebuildRows: true);

            // Finish processing state
            _anyStoreApps = allEntries.Any(x => x.UninstallerKind == UninstallerType.StoreApp);
            _anyWinFeatures = allEntries.Any(x => x.UninstallerKind == UninstallerType.WindowsFeature);
            _anyOrphans = allEntries.Any(x => x.IsOrphaned);
            _anyProtected = allEntries.Any(x => x.IsProtected);
            _anySysComponents = allEntries.Any(x => x.SystemComponent);
            _anyUpdates = allEntries.Any(x => x.IsUpdate);
            _anyInvalid = allEntries.Any(x => !x.IsValid);
            _anyTweaks = allEntries.Any(x => x.IsScriptTweak);

            PropertiesSidebar.StoreAppsEnabled = _anyStoreApps;
            PropertiesSidebar.WinFeaturesEnabled = _anyWinFeatures;
            PropertiesSidebar.ShowTweaksEnabled = _anyTweaks;
            PropertiesSidebar.OrphansEnabled = _anyOrphans;
            PropertiesSidebar.ProtectedEnabled = _anyProtected;
            PropertiesSidebar.SysCompEnabled = _anySysComponents;
            PropertiesSidebar.UpdatesEnabled = _anyUpdates;
            PropertiesSidebar.InvalidEnabled = _anyInvalid;

            var isFirstRefresh = !_firstRefreshDone;
            _firstRefreshDone = true;
            _listLoading = false;

            UpdateFilterAndView();

            if (isFirstRefresh)
            {
                // Load uninstall list passed on the command line
                var listPath = StartupArgumentTools.GetStartupUninstallListPath(Environment.GetCommandLineArgs());
                if (!string.IsNullOrEmpty(listPath))
                {
                    try
                    {
                        ListEditor.LoadUninstallList(listPath);
                    }
                    catch (Exception ex)
                    {
                        await MessageBoxes.GenericErrorAsync(this, ex);
                    }
                }

                if (!IsAdvancedFilteringEnabled && _settings.MiscAutoLoadDefaultList)
                {
                    try
                    {
                        var defaultPath = Path.Combine(Program.AssemblyLocation.FullName, AppInfo.DefaultUninstallListFilename);
                        if (File.Exists(defaultPath))
                            ListEditor.LoadUninstallList(defaultPath);
                    }
                    catch (Exception ex)
                    {
                        await MessageBoxes.GenericErrorAsync(this, ex);
                    }
                }
            }

            LockApplication(false);

            // After unlock so the first-run dialogs and feedback are not blocked by the busy overlay.
            if (isFirstRefresh && !_shownFirstRunUi)
            {
                _shownFirstRunUi = true;
                var isFirstRun = _settings.MiscFirstRun;
                if (isFirstRun)
                {
                    await FirstStartWindow.ShowAsync(this, false);
                    UpdateService.AutoUpdate(() => _firstRefreshDone,
                        version => Dispatcher.UIThread.Post(() => _ = UpdateService.AskAndBeginUpdateAsync(version, this)));
                }

                if (Program.IsAfterUpgrade || isFirstRun)
                    await NewsPopup.ShowPopupAsync(this);
            }

            FilterEditor.FocusSearchbox();

            if (_refreshRequestedWhileLoading)
                _ = InitiateListRefreshAsync();
        }

        // =====================================================================
        // Selection / status bar
        // =====================================================================

        private bool CheckboxMode => _settings.UninstallerListUseCheckboxes;

        private List<UninstallerRow> GetSelectedRows()
        {
            return CheckboxMode
                ? _allRows.Where(r => r.IsChecked).ToList()
                : TableView.GetVisualSelection().ToList();
        }

        private List<ApplicationUninstallerEntry> GetSelectedEntries()
        {
            return GetSelectedRows().Select(r => r.Entry).ToList();
        }

        private int SelectedCount => GetSelectedRows().Count;

        private void OnRowCheckedChanged(object? sender, EventArgs e)
        {
            if (_suppressRowEvents || _disposed) return;
            UpdateSelectionStatus();
        }

        private void OnVisualSelectionChanged()
        {
            if (_disposed) return;
            if (!CheckboxMode)
                UpdateSelectionStatus();
        }

        private void UpdateSelectionStatus()
        {
            var selectedRows = GetSelectedRows();
            var count = selectedRows.Count;
            StatusText.Text = count > 0
                ? string.Format(CultureInfo.CurrentCulture, Localisable.MainWindow_Statusbar_StatusSelection, count)
                : Localisable.MainWindow_Statusbar_StatusReady;

            var selectedSize = selectedRows.Select(x => x.Entry.EstimatedSize).DefaultIfEmpty(FileSize.Empty)
                .Aggregate((a, b) => a + b);
            SizeText.Text = selectedSize.ToString();

            RefreshSelectionState();
            UpdateTreemapSelection();
        }

        private void UpdateStatusText(string text)
        {
            StatusText.Text = string.IsNullOrEmpty(text) ? Localisable.MainWindow_Statusbar_StatusReady : text;
        }

        private void ResetHoverStatus()
        {
            UpdateSelectionStatus();
        }

        private void RefreshSelectionState()
        {
            var anySelected = SelectedCount > 0;
            var selected = GetSelectedEntries();
            BasicOperationsMenuItem.IsEnabled = anySelected;
            AdvancedOperationsMenuItem.IsEnabled = anySelected;
            UninstallButton.IsEnabled = anySelected;
            QuietUninstallButton.IsEnabled = anySelected;
            PropertiesButton.IsEnabled = anySelected;
            ModifyButton.IsEnabled = selected.Count == 1 && !string.IsNullOrEmpty(selected[0].ModifyPath);
            ModifyMenuItem.IsEnabled = ModifyButton.IsEnabled;
        }

        private void ChangeSelection(IEnumerable<UninstallerRow> rows)
        {
            var list = rows.Distinct().Where(r => _allRows.Contains(r)).ToList();
            _suppressRowEvents = true;
            try
            {
                if (CheckboxMode)
                {
                    var set = new HashSet<UninstallerRow>(list);
                    foreach (var row in _allRows)
                        row.SetChecked(set.Contains(row));
                }

                TableView.SetVisualSelection(list, true);
            }
            finally
            {
                _suppressRowEvents = false;
            }

            UpdateSelectionStatus();
        }

        private void SelectAllItems()
        {
            var selected = GetSelectedRows();
            ChangeSelection(selected.Union(_filteredRows));
        }

        private void DeselectAllItems()
        {
            var selected = GetSelectedRows();
            ChangeSelection(selected.Except(_filteredRows));
        }

        private void InvertSelectedItems()
        {
            var selected = GetSelectedRows();
            ChangeSelection(_filteredRows.Except(selected));
        }

        private void OnSelectAllClick(object? sender, RoutedEventArgs e) => SelectAllItems();
        private void OnSelectNoneClick(object? sender, RoutedEventArgs e) => DeselectAllItems();
        private void OnSelectInvertClick(object? sender, RoutedEventArgs e) => InvertSelectedItems();

        private void OnRowDoubleClicked(object? sender, UninstallerRow row)
        {
            // Double click acts on the clicked row; in checkbox mode only that row is selected (same as original CellEditStarting).
            if (CheckboxMode && !row.IsChecked)
            {
                _suppressRowEvents = true;
                foreach (var r in _allRows)
                    r.SetChecked(ReferenceEquals(r, row));
                _suppressRowEvents = false;
                TableView.SetVisualSelection(new[] { row });
                UpdateSelectionStatus();
            }

            switch (_settings.UninstallerListDoubleClickAction)
            {
                case UninstallerListDoubleClickAction.DoNothing:
                    break;
                case UninstallerListDoubleClickAction.OpenProperties:
                    _ = OpenPropertiesAsync();
                    break;
                case UninstallerListDoubleClickAction.Uninstall:
                    _ = RunUninstallAsync(false);
                    break;
            }
        }

        // =====================================================================
        // Treemap
        // =====================================================================

        private void RefreshTreemap()
        {
            if (!_settings.ShowTreeMap) return;
            TreeMap.Populate(_filteredRows.Select(r => r.Entry));
            UpdateTreemapSelection();
        }

        private void UpdateTreemapFromFiltered()
        {
            if (!_settings.ShowTreeMap) return;
            TreeMap.Populate(_filteredRows.Select(r => r.Entry));
            UpdateTreemapSelection();
        }

        private void UpdateTreemapSelection()
        {
            if (!_settings.ShowTreeMap) return;
            TreeMap.SetSelectedObjects(GetSelectedRows().Select(r => r.Entry));
        }

        private void OnTreeMapSliceClicked(object? sender, TreeMapSliceEventArgs args)
        {
            var list = args.Objects.Select(e => _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry, e))).Where(r => r != null).Cast<UninstallerRow>().ToList();
            if (args.AddToSelection)
                list.AddRange(GetSelectedRows());
            ChangeSelection(list);
            if (list.Count > 0)
                TableView.ScrollToRow(list[0]);
        }

        private void OnTreeMapSliceRightClicked(object? sender, TreeMapSliceEventArgs args)
        {
            var row = _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry, args.Objects.FirstOrDefault()));
            if (row == null) return;
            if (!args.AddToSelection && !GetSelectedRows().Contains(row))
                ChangeSelection(new[] { row });
            if (CheckboxMode && !row.IsChecked)
                row.SetChecked(true);
            ListContextMenu.Open(TreeMap);
        }

        private void OnTreeMapSliceHovered(object? sender, TreeMapSliceEventArgs args)
        {
            var names = string.Join("; ", args.Objects.Select(x => x.DisplayName));
            var size = FileSize.SumFileSizes(args.Objects.Select(x => x.EstimatedSize));
            StatusText.Text = names;
            SizeText.Text = size.ToString();
        }

        // =====================================================================
        // Locking / visibility helpers
        // =====================================================================

        private void LockApplication(bool value)
        {
            if (_disposed) return;
            if (Dispatcher.UIThread.CheckAccess())
                ApplyBusyState(value);
            else
                Dispatcher.UIThread.Post(() => ApplyBusyState(value));
        }

        private void ApplyBusyState(bool value)
        {
            if (_disposed) return;
            _busyLockCount = Math.Max(0, _busyLockCount + (value ? 1 : -1));
            var busy = _busyLockCount > 0;
            // Important: the indeterminate animation must only run while the overlay is actually shown, otherwise its
            // animation clock keeps the render loop busy forever after the first busy period.
            BusyOverlay.IsVisible = busy;
            BusyProgress.IsIndeterminate = busy;
            RootGrid.IsEnabled = !busy;
            Cursor = busy ? new Cursor(StandardCursorType.Wait) : Cursor.Default;
        }

        private void SetVisibleForUninstall(bool visible)
        {
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(() => SetVisibleForUninstall(visible));
                return;
            }

            if (_disposed) return;
            try
            {
                if (!visible)
                {
                    _previousLegendState = _settings.UninstallerListShowLegend ? "1" : "0";
                    Hide();
                }
                else
                {
                    if (!IsVisible)
                    {
                        Show();
                        if (_settings.MiscUserRatings) { /* no-op */ }
                    }

                    Activate();
                    if (_previousLegendState != null)
                    {
                        _settings.UninstallerListShowLegend = _previousLegendState == "1";
                        _previousLegendState = null;
                    }

                    UpdateLegendAvailability();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        // =====================================================================
        // Advanced filtering (uninstall lists)
        // =====================================================================

        private void OnAdvancedFilteringClick(object? sender, RoutedEventArgs e)
        {
            if (IsAdvancedFilteringEnabled) return;
            _settings.ToolbarsShowSettings = true;
            ListEditor.LoadUninstallList(new UninstallList(GenerateEquivalentFilter()));
        }

        private async void OnOpenUninstallListClick(object? sender, RoutedEventArgs e)
        {
            if (!_settings.ToolbarsShowSettings)
                _settings.ToolbarsShowSettings = true;
            await ListEditor.OpenListAsync();
        }

        private void OnListEditorCurrentListChanged()
        {
            RefreshSidebarVisibility();
            UpdateLegendAvailability();
            UpdateFilterAndView();
            RefreshTitleBar();
        }

        private void OnListEditorFiltersChanged()
        {
            RefreshTitleBar();
            UpdateLegendAvailability();
            UpdateFilterAndView();
        }

        private void OnExcludeClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            ListEditor.AddFiltersFromEntries(selected, true);
        }

        private void OnIncludeClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            ListEditor.AddFiltersFromEntries(selected, false);
        }

        // =====================================================================
        // Quick filters (ported from MainWindow.cs)
        // =====================================================================

        private void OnQuickFiltersMenuOpened(object? sender, RoutedEventArgs e)
        {
            var simple = !IsAdvancedFilteringEnabled;
            QuickFilterUnregisteredItem.IsEnabled = simple;
            QuickFilterUpdatesItem.IsEnabled = simple;
            QuickFilterInvalidItem.IsEnabled = simple;
            QuickFilterStoreAppsItem.IsEnabled = simple;
            QuickFilterWinFeaturesItem.IsEnabled = simple;
        }

        /// <summary>
        ///     Applies a quick filter preset (same setting changes as the original handlers) inside a single batch so
        ///     the list is refreshed only once after all settings and the search condition were updated.
        /// </summary>
        private void ApplyQuickFilter(Action<Settings> mutate)
        {
            if (IsAdvancedFilteringEnabled) return;
            BatchSettingsUpdate(() => mutate(_settings));
        }

        private void ApplyEverythingPreset(Settings s)
        {
            FilterEditor.Search(null, ComparisonMethod.Any);
            s.AdvancedDisplayOrphans = true;
            s.FilterHideMicrosoft = false;
            s.FilterShowSystemComponents = true;
            s.FilterShowProtected = true;
            s.FilterShowUpdates = true;
            s.FilterShowWinFeatures = true;
            s.FilterShowStoreApps = true;
            s.FilterShowTweaks = true;
        }

        private void OnQuickFilterAutoStartClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                FilterEditor.Search(true.ToString(), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.HasStartups));
                s.AdvancedDisplayOrphans = true;
                s.FilterHideMicrosoft = false;
                s.FilterShowSystemComponents = true;
                s.FilterShowProtected = true;
                s.FilterShowUpdates = true;
                s.FilterShowWinFeatures = true;
                s.FilterShowStoreApps = true;
                s.FilterShowTweaks = true;
            });
        }

        private void OnQuickFilterDefaultClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                FilterEditor.Search(null, ComparisonMethod.Any);
                s.AdvancedDisplayOrphans = true;
                s.FilterHideMicrosoft = true;
                s.FilterShowSystemComponents = false;
                s.FilterShowProtected = false;
                s.FilterShowUpdates = false;
                s.FilterShowWinFeatures = false;
                s.FilterShowStoreApps = true;
                s.FilterShowTweaks = true;
            });
        }

        private void OnQuickFilterBasicClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                FilterEditor.Search(null, ComparisonMethod.Any);
                s.AdvancedDisplayOrphans = false;
                s.FilterHideMicrosoft = true;
                s.FilterShowSystemComponents = false;
                s.FilterShowProtected = false;
                s.FilterShowUpdates = false;
                s.FilterShowWinFeatures = false;
                s.FilterShowStoreApps = true;
                s.FilterShowTweaks = false;
            });
        }

        private void OnQuickFilterSystemComponentsClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                FilterEditor.Search(true.ToString(), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.SystemComponent));
                s.AdvancedDisplayOrphans = false;
                s.FilterHideMicrosoft = false;
                s.FilterShowSystemComponents = true;
                s.FilterShowProtected = false;
                s.FilterShowUpdates = false;
                s.FilterShowWinFeatures = true;
                s.FilterShowStoreApps = true;
                s.FilterShowTweaks = true;
            });
        }

        private void OnQuickFilterEverythingClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(ApplyEverythingPreset);
        }

        private void OnQuickFilterWebBrowsersClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                FilterEditor.Search(true.ToString(), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsWebBrowser));
                s.AdvancedDisplayOrphans = true;
                s.FilterHideMicrosoft = false;
                s.FilterShowSystemComponents = true;
                s.FilterShowProtected = true;
                s.FilterShowUpdates = true;
                s.FilterShowWinFeatures = true;
                s.FilterShowStoreApps = true;
                s.FilterShowTweaks = true;
            });
        }

        private void OnQuickFilterTweaksClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                ApplyEverythingPreset(s);
                FilterEditor.Search(true.ToString(), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsScriptTweak));
            });
        }

        private void OnQuickFilterUnregisteredClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                ApplyEverythingPreset(s);
                s.AdvancedDisplayOrphans = true;
                FilterEditor.Search(true.ToString(), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsOrphaned));
            });
        }

        private void OnQuickFilterUpdatesClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                s.FilterShowUpdates = true;
                FilterEditor.Search(true.ToString(), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsUpdate));
            });
        }

        private void OnQuickFilterInvalidClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                ApplyEverythingPreset(s);
                s.AdvancedTestInvalid = true;
                FilterEditor.Search(false.ToString(), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsValid));
            });
        }

        private void OnQuickFilterWinFeaturesClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                s.FilterShowWinFeatures = true;
                FilterEditor.Search(nameof(UninstallerType.WindowsFeature), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind));
            });
        }

        private void OnQuickFilterStoreAppsClick(object? sender, RoutedEventArgs e)
        {
            ApplyQuickFilter(s =>
            {
                s.FilterShowStoreApps = true;
                FilterEditor.Search(nameof(UninstallerType.StoreApp), ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.UninstallerKind));
            });
        }
        private void OnSearchMenuClick(object? sender, RoutedEventArgs e)
        {
            if (!_settings.ToolbarsShowSettings)
                _settings.ToolbarsShowSettings = true;
            if (IsAdvancedFilteringEnabled)
            {
                // Search box lives in the basic sidebar; switch back is not forced, just focus the list.
                TableView.RowsControl.Focus();
                return;
            }

            FilterEditor.FocusSearchbox();
        }

        // =====================================================================
        // Uninstall / junk / export flows
        // =====================================================================

        private Task RunUninstallAsync(bool quiet)
        {
            return _appUninstaller.RunUninstallAsync(GetSelectedEntries().ToArray(), _allUninstallersSnapshot(), quiet);
        }

        private IEnumerable<ApplicationUninstallerEntry> _allUninstallersSnapshot()
        {
            return _allRows.Select(r => r.Entry).ToList();
        }

        private void OnUninstallClick(object? sender, RoutedEventArgs e) => _ = RunUninstallAsync(false);
        private void OnQuietUninstallClick(object? sender, RoutedEventArgs e) => _ = RunUninstallAsync(true);

        private async void OnManualUninstallClick(object? sender, RoutedEventArgs e)
        {
            var items = GetSelectedEntries().ToArray();
            var protectedItems = items.Where(x => x.IsProtected).ToArray();
            if (!_settings.AdvancedDisableProtection && protectedItems.Any())
            {
                if (await MessageBoxes.ProtectedItemsWarningQuestionAsync(protectedItems.Select(x => x.DisplayName).ToArray(), this) ==
                    MessageBoxes.PressedButton.Cancel)
                    return;
                items = items.Where(x => !x.IsProtected).ToArray();
            }

            if (items.Length == 0)
            {
                await MessageBoxes.NoUninstallersSelectedInfoAsync(this);
                return;
            }

            await _appUninstaller.AdvancedUninstallAsync(items, _allUninstallersSnapshot());
        }

        private void OnMsiInstallClick(object? sender, RoutedEventArgs e) =>
            _ = _appUninstaller.UninstallUsingMsiAsync(MsiUninstallModes.InstallModify, GetSelectedEntries());

        private void OnMsiUninstallClick(object? sender, RoutedEventArgs e) =>
            _ = _appUninstaller.UninstallUsingMsiAsync(MsiUninstallModes.Uninstall, GetSelectedEntries());

        private void OnMsiQuietUninstallClick(object? sender, RoutedEventArgs e) =>
            _ = _appUninstaller.UninstallUsingMsiAsync(MsiUninstallModes.QuietUninstall, GetSelectedEntries());

        private void OnModifyClick(object? sender, RoutedEventArgs e) =>
            _ = _appUninstaller.ModifyAsync(GetSelectedEntries());

        private async void OnCleanUpProgramFilesClick(object? sender, RoutedEventArgs e)
        {
            await _appUninstaller.SearchForAndRemoveProgramFilesJunkAsync(_allUninstallersSnapshot());
        }

        private async void OnTargetClick(object? sender, RoutedEventArgs e)
        {
            var results = await TargetWindow.ShowDialogAsync(this, SetVisibleForUninstall);
            if (results == null) return;
            var apps = AppUninstallerService.GetApplicationsFromDirectories(_allUninstallersSnapshot(), results);
            if (apps.Count == 0)
            {
                await MessageBoxes.UninstallFromDirectoryNothingFoundAsync(this);
                return;
            }

            await _appUninstaller.RunUninstallAsync(apps, _allUninstallersSnapshot(), true);
        }

        private async void OnUninstallFromDirectoryClick(object? sender, RoutedEventArgs e)
        {
            await _appUninstaller.UninstallFromDirectoryAsync(_allUninstallersSnapshot());
        }

        private async void OnPropertiesClick(object? sender, RoutedEventArgs e)
        {
            await OpenPropertiesAsync();
        }

        private async Task OpenPropertiesAsync()
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            await PropertiesWindow.ShowPropertiesDialogAsync(this, selected);
        }

        private async void OnOpenAdvancedClipboardCopyClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            await AdvancedClipboardCopyWindow.ShowDialogAsync(this, selected);
        }

        private void OnExitClick(object? sender, RoutedEventArgs e)
        {
            Close();
        }

        private async void OnExportSelectedClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            var path = await PickSaveFileAsync("Export selected uninstaller properties", "ExportedApplications.xml", "xml",
                "XML files", "*.xml");
            if (string.IsNullOrEmpty(path)) return;
            await AppUninstallerService.ExportUninstallersAsync(selected, path, this);
        }

        private async void OnExportBatchScriptClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            var path = await PickSaveFileAsync("Export to a batch uninstall script", "UninstallApplications.bat", "bat",
                "Batch file", "*.bat");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                File.WriteAllLines(path,
                    new[] { "@echo off", "echo BCU Generated batch uninstall script" }.Concat(
                        selected.Select(x => x.QuietUninstallPossible ? x.QuietUninstallString : x.UninstallString)
                            .Where(x => !string.IsNullOrEmpty(x))
                    ).Concat(new[] { "pause", "exit" }).ToArray());
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private async void OnExportStoreAppsScriptClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (!selected.Any(x => x.UninstallerKind == UninstallerType.StoreApp)) return;
            var path = await PickSaveFileAsync("Create PowerShell remove script for Store Apps", "RemoveStoreApps.ps1", "ps1",
                "PowerShell script", "*.ps1");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                File.WriteAllLines(path, StoreAppFactory.ToPowerShellRemoveCommands(selected).ToArray());
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private async Task<string?> PickSaveFileAsync(string title, string suggestedName, string extension,
            string typeName, string pattern)
        {
            try
            {
                var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (storage == null) return null;
                var options = new FilePickerSaveOptions
                {
                    Title = title,
                    SuggestedFileName = suggestedName,
                    DefaultExtension = extension,
                    ShowOverwritePrompt = true,
                    FileTypeChoices = new[]
                    {
                        new FilePickerFileType(typeName) { Patterns = new[] { pattern } },
                        FilePickerFileTypes.All
                    }
                };
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop))
                {
                    try { options.SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(desktop); } catch { /* optional */ }
                }

                var file = await storage.SaveFilePickerAsync(options);
                return file?.TryGetLocalPath();
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
                return null;
            }
        }

        // =====================================================================
        // Clipboard / explorer / web / online search
        // =====================================================================

        private async Task CopyToClipboardAsync(IEnumerable<string> inputLines)
        {
            var text = string.Join("\r\n", inputLines.OrderBy(t => t).ToArray());
            if (text.IsNotEmpty())
            {
                try
                {
                    var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                    if (clipboard != null)
                        await clipboard.SetTextAsync(text);
                }
                catch (Exception ex)
                {
                    await MessageBoxes.GenericErrorAsync(this, ex);
                }
            }
            else
            {
                await MessageBoxes.NothingToCopyAsync(this);
            }
        }

        private void OnClipboardCopyFullInfoClick(object? sender, RoutedEventArgs e) =>
            _ = CopyToClipboardAsync(GetSelectedEntries().Select(z => z.ToLongString()));

        private void OnClipboardCopyProgramNameClick(object? sender, RoutedEventArgs e) =>
            _ = CopyToClipboardAsync(GetSelectedEntries().Select(z => z.DisplayName));

        private void OnClipboardCopyRegistryPathClick(object? sender, RoutedEventArgs e) =>
            _ = CopyToClipboardAsync(GetSelectedEntries().Select(z => z.RegistryPath));

        private void OnClipboardCopyUninstallStringClick(object? sender, RoutedEventArgs e) =>
            _ = CopyToClipboardAsync(GetSelectedEntries().Select(z => z.UninstallString));

        private void OnClipboardCopyGuidsClick(object? sender, RoutedEventArgs e) =>
            _ = CopyToClipboardAsync(GetSelectedEntries().Select(z => z.BundleProviderKey.ToString("B").ToUpperInvariant()));

        private async void OnOpenInstallLocationClick(object? sender, RoutedEventArgs e)
        {
            var sourceDirs = GetSelectedEntries().Where(x => x.InstallLocation.IsNotEmpty())
                .Select(y => y.InstallLocation).ToList();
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

        private async void OnOpenInstallationSourceClick(object? sender, RoutedEventArgs e)
        {
            var sourceDirs = GetSelectedEntries().Where(x => x.InstallSource.IsNotEmpty())
                .Select(y => y.InstallSource).ToList();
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

        private async void OnOpenUninstallerLocationClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries().Where(x => x.UninstallerFullFilename.IsNotEmpty()).ToList();
            if (await MessageBoxes.OpenDirectoriesMessageBoxAsync(selected.Count, this))
            {
                try
                {
                    selected.ForEach(x =>
                    {
                        if (File.Exists(x.UninstallerFullFilename))
                            WindowsTools.OpenExplorerFocusedOnObject(x.UninstallerFullFilename);
                        else
                            Process.Start(new ProcessStartInfo(x.UninstallerLocation) { UseShellExecute = true });
                    });
                }
                catch (Exception ex)
                {
                    await MessageBoxes.OpenDirectoryErrorAsync(ex, this);
                }
            }
        }

        private void OnOpenAssociatedWebPageClick(object? sender, RoutedEventArgs e)
        {
            var urls = GetSelectedEntries().Select(y => y.GetAboutUri()).Where(x => x != null).Cast<Uri>().ToList();
            _ = UrlOpener.OpenUrlsAsync(this, urls);
        }

        private void OnSearchGoogleClick(object? sender, RoutedEventArgs e) =>
            _ = OnlineSearchService.SearchGoogleAsync(GetSelectedEntries(), this);

        private void OnSearchAlternativeToClick(object? sender, RoutedEventArgs e) =>
            _ = OnlineSearchService.SearchAlternativeToAsync(GetSelectedEntries(), this);

        private void OnSearchSlantCoClick(object? sender, RoutedEventArgs e) =>
            _ = OnlineSearchService.SearchSlantCoAsync(GetSelectedEntries(), this);

        private void OnSearchFossHubClick(object? sender, RoutedEventArgs e) =>
            _ = OnlineSearchService.SearchFosshubAsync(GetSelectedEntries(), this);

        private void OnSearchSourceForgeClick(object? sender, RoutedEventArgs e) =>
            _ = OnlineSearchService.SearchSourceforgeAsync(GetSelectedEntries(), this);

        private void OnSearchGithubClick(object? sender, RoutedEventArgs e) =>
            _ = OnlineSearchService.SearchGithubAsync(GetSelectedEntries(), this);

        private void OnSearchFileHippoClick(object? sender, RoutedEventArgs e) =>
            _ = OnlineSearchService.SearchFilehippoAsync(GetSelectedEntries(), this);

        // =====================================================================
        // Ratings / custom notes / rename / registry / autostart
        // =====================================================================

        private void OnRateClick(object? sender, RoutedEventArgs e)
        {
            _ = RateEntriesAsync(GetSelectedEntries());
        }

        private async Task RateEntriesAsync(IReadOnlyList<ApplicationUninstallerEntry> entries)
        {
            await RatingService.Instance.RateEntriesAsync(this, entries);
            if (_settings.MiscUserRatings)
                _ = Task.Run(() => RatingService.Instance.InitializeRatings());
        }

        private async void OnEditCustomNoteClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            string title;
            var existingNote = string.Empty;
            if (selected.Count == 1)
            {
                title = selected[0].DisplayName;
                existingNote = selected[0].CustomNote ?? string.Empty;
            }
            else
            {
                title = $"{selected.Count} items";
                var firstNote = selected[0].CustomNote ?? string.Empty;
                if (selected.All(x => (x.CustomNote ?? string.Empty) == firstNote))
                    existingNote = firstNote;
            }

            var output = await TextInputDialog.ShowAsync(this, "Custom Note for " + title,
                "Enter a custom note for the selected application(s). Notes are shown in the application list and Properties.",
                existingNote, "OK", "Cancel", multiline: true);
            if (output == null) return;
            foreach (var entry in selected)
                entry.CustomNote = output;
            foreach (var row in _allRows.Where(r => selected.Contains(r.Entry)))
                row.RefreshVisuals();
            UpdateFilterAndView();
        }

        private async void OnRenameClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count != 1)
            {
                await MessageBoxes.CanSelectOnlyOneItemInfoAsync(this);
                return;
            }

            var entry = selected[0];
            if (!_settings.AdvancedDisableProtection && entry.IsProtected)
            {
                await MessageBoxes.ProtectedItemErrorAsync(entry.DisplayName, this);
                return;
            }

            if (!entry.IsRegistered)
            {
                await MessageBoxes.CantRenameUninstallerKindAsync(entry.DisplayName, entry.UninstallerKind, this);
                return;
            }

            var output = await TextInputDialog.ShowAsync(this,
                Localisable.MainWindow_Rename_Title,
                string.Format(CultureInfo.InvariantCulture, Localisable.MainWindow_Rename_Description, entry.DisplayName),
                entry.DisplayName, Buttons.ButtonOk, Buttons.ButtonCancel, false, true);
            if (output == null) return;
            try
            {
                if (entry.Rename(output))
                    ReloadUninstallers();
                else
                    await MessageBoxes.InvalidNewEntryNameAsync(this);
            }
            catch (Exception exception)
            {
                await MessageBoxes.GenericErrorAsync(this, exception);
            }
        }

        private async void OnDeleteRegistryEntriesClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            var items = selected.ToArray();
            var protectedItems = items.Where(x => x.IsProtected).ToArray();
            if (!_settings.AdvancedDisableProtection && protectedItems.Any())
            {
                if (await MessageBoxes.ProtectedItemsWarningQuestionAsync(protectedItems.Select(x => x.DisplayName).ToArray(), this) ==
                    MessageBoxes.PressedButton.Cancel)
                    return;
                items = items.Where(x => !x.IsProtected).ToArray();
            }

            if (!items.Any() || !await MessageBoxes.DeleteRegKeysConfirmationAsync(items.Select(x => x.DisplayName).ToArray()))
                return;
            foreach (var item in items)
            {
                try
                {
                    if (item.IsRegistered) RegistryTools.RemoveRegistryKey(item.RegistryPath);
                }
                catch (Exception ex)
                {
                    await MessageBoxes.GenericErrorAsync(this, ex);
                }
            }

            ReloadUninstallers();
        }

        private async void OnCreateRegistryBackupClick(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0) return;
            var path = await PickSaveFileAsync("Create registry backup", "RegistryBackup.reg", "reg", "Registry files", "*.reg");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                RegistryTools.ExportRegistry(path, selected.Select(x => x.RegistryPath));
            }
            catch (Exception ex)
            {
                await MessageBoxes.ExportFailedAsync(ex.Message, this);
            }
        }

        private async void OnOpenInRegeditClick(object? sender, RoutedEventArgs e)
        {
            var targetEntry = GetSelectedEntries().FirstOrDefault(x => x.RegKeyStillExists());
            if (targetEntry == null) return;
            try
            {
                RegistryTools.OpenRegKeyInRegedit(targetEntry.RegistryPath);
            }
            catch (IOException ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private async void OnDisableAutostartClick(object? sender, RoutedEventArgs e)
        {
            foreach (var uninstaller in GetSelectedEntries())
            {
                if (uninstaller.StartupEntries == null) continue;
                foreach (var entry in uninstaller.StartupEntries)
                {
                    try
                    {
                        entry.Disabled = true;
                    }
                    catch (Exception ex)
                    {
                        await MessageBoxes.GenericErrorAsync(this, ex);
                    }
                }

                var row = _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry, uninstaller));
                row?.RefreshVisuals();
            }
        }

        // =====================================================================
        // Tools
        // =====================================================================

        private async void OnOpenStartupManagerClick(object? sender, RoutedEventArgs e)
        {
            var results = await StartupManagerWindow.ShowManagerDialogAsync(this);
            UpdateStatusText(Localisable.MainWindow_Statusbar_RefreshingStartup);
            try
            {
                ApplicationUninstallerFactory.AttachStartupEntries(_allRows.Select(r => r.Entry), results);
                foreach (var row in _allRows)
                    row.RefreshVisuals();
                UpdateFilterAndView();
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }

            UpdateStatusText(string.Empty);
        }

        private void OnOpenProgramsAndFeaturesClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                WindowsTools.OpenControlPanelApplet(ControlPanelCanonicalNames.ProgramsAndFeatures);
            }
            catch (Exception ex)
            {
                _ = MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private void OnOpenSystemRecoveryClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                WindowsTools.OpenControlPanelApplet(ControlPanelCanonicalNames.Recovery);
            }
            catch (Exception ex)
            {
                _ = MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private void OnTryToInstallNet35Click(object? sender, RoutedEventArgs e)
        {
            StartProcessSafely(DismTools.DismFullPath, "/Online /Enable-Feature /FeatureName:NetFx3 /All");
        }

        private void OnStartDiskCleanupClick(object? sender, RoutedEventArgs e)
        {
            StartProcessSafely("cleanmgr.exe");
        }

        private void OnTroubleshootUninstallClick(object? sender, RoutedEventArgs e)
        {
            var toolPath = Path.Combine(Program.AssemblyLocation.FullName,
                @"Resources\MicrosoftProgram_Install_and_Uninstall.meta.diagcab");
            StartProcessSafely(toolPath);
        }

        private async void OnCreateRestorePointClick(object? sender, RoutedEventArgs e)
        {
            LockApplication(true);
            try
            {
                await SystemRestoreService.BeginSysRestoreAsync(0, false, this);
            }
            catch (Exception exception)
            {
                await MessageBoxes.GenericErrorAsync(this, exception);
            }
            finally
            {
                LockApplication(false);
            }
        }

        private void StartProcessSafely(string fileName, string? arguments = null)
        {
            try
            {
                var info = new ProcessStartInfo(fileName) { UseShellExecute = true };
                if (!string.IsNullOrEmpty(arguments))
                    info.Arguments = arguments;
                Process.Start(info);
            }
            catch (Exception ex)
            {
                _ = MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        // =====================================================================
        // Settings / help / about / updates / debug
        // =====================================================================

        private async void OnSettingsClick(object? sender, RoutedEventArgs e)
        {
            await SettingsWindow.ShowDialogAsync(this, SettingsTab.General);
        }

        private void OnHelpClick(object? sender, RoutedEventArgs e)
        {
            MessageBoxes.DisplayHelp();
        }

        private async void OnCheckForUpdatesClick(object? sender, RoutedEventArgs e)
        {
            LockApplication(true);
            try
            {
                await UpdateService.LookForUpdatesAsync(this);
            }
            finally
            {
                LockApplication(false);
            }
        }

        private async void OnSubmitFeedbackClick(object? sender, RoutedEventArgs e)
        {
            await FeedbackBox.ShowFeedbackBoxAsync(this, false);
        }

        private async void OnResetSettingsClick(object? sender, RoutedEventArgs e)
        {
            if (await MessageBoxes.ResetSettingsConfirmationAsync(this) != MessageBoxes.PressedButton.Yes)
                return;
            try
            {
                _settings.Reset();
                _settings.Save();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            if (await MessageBoxes.RestartNeededForSettingChangeQuestionAsync(this))
                Program.Restart();
        }

        private void OnUninstallBcuClick(object? sender, RoutedEventArgs e)
        {
            _ = _appUninstaller.AskToSelfUninstallAsync();
        }

        private async void OnAboutClick(object? sender, RoutedEventArgs e)
        {
            var about = new AboutWindow();
            await about.ShowDialog(this);
        }

        private async void OnStartSetupWizardClick(object? sender, RoutedEventArgs e)
        {
            await FirstStartWindow.ShowAsync(this, true);
        }

        private void OnOpenDebugWindowClick(object? sender, RoutedEventArgs e)
        {
            if (_debugWindow == null || !_debugWindow.IsVisible)
            {
                _debugWindow = new DebugWindow();
                _debugWindow.Show(this);
            }
            else
            {
                _debugWindow.Activate();
            }
        }

        // =====================================================================
        // Menu state handlers
        // =====================================================================

        private void OnFileMenuOpened(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            ExportSelectedMenuItem.IsEnabled = selected.Count > 0;
            ExportBatchMenuItem.IsEnabled = selected.Count > 0;
            ExportStoreAppsMenuItem.IsEnabled = selected.Any(x => x.UninstallerKind == UninstallerType.StoreApp);
        }

        private void OnBasicOperationsMenuOpened(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            UninstallMenuItem.IsEnabled = selected.Count > 0;
            QuietUninstallMenuItem.IsEnabled = selected.Count > 0;
            ShowPropertiesMenuItem.IsEnabled = selected.Count > 0;
            ModifyMenuItem.IsEnabled = selected.Count == 1 && !string.IsNullOrEmpty(selected.FirstOrDefault()?.ModifyPath);
        }

        private void OnAdvancedOperationsMenuOpened(object? sender, RoutedEventArgs e)
        {
            var selected = GetSelectedEntries();
            OpenRegeditMenuItem.IsEnabled = selected.Count == 1;
            DeleteRegistryMenuItem.IsEnabled = selected.Count > 0;
            CreateBackupMenuItem.IsEnabled = selected.Count > 0;
            MsiUninstallMenuItem.IsEnabled = selected.Count == 1;
            DisableAutostartMenuItem.IsEnabled = selected.Any(u => u.StartupEntries != null && u.StartupEntries.Any(se => !se.Disabled));

            // Rebuild the "Take ownership" submenu from current selection
            TakeOwnershipMenuItem.Items.Clear();
            var directories = selected
                .SelectMany(x => new[] { x.InstallLocation, x.UninstallerLocation })
                .Where(dir => !string.IsNullOrEmpty(dir))
                .DistinctBy(x => x.ToLowerInvariant())
                .OrderBy(x => x)
                .ToList();
            foreach (var dir in directories)
            {
                var target = dir;
                var item = new MenuItem { Header = dir };
                item.Click += (_, _) => StartProcessSafely("cmd.exe",
                    $"/c takeown /f \"{target}\" && icacls \"{target}\" /grant administrators:F && pause");
                TakeOwnershipMenuItem.Items.Add(item);
            }

            TakeOwnershipMenuItem.IsEnabled = directories.Count > 0;
        }

        private void OnToolsMenuOpened(object? sender, RoutedEventArgs e)
        {
            InstallNet35MenuItem.IsEnabled = DismTools.DismIsAvailable && !WindowsTools.CheckNetFramework35Installed();
            CreateRestorePointMenuItem.IsEnabled = SysRestore.SysRestoreAvailable();
        }

        private void OnHelpMenuOpened(object? sender, RoutedEventArgs e)
        {
            UninstallBcuMenuItem.IsEnabled = Program.IsInstalled;
        }

        // =====================================================================
        // Context menu
        // =====================================================================

        private void OnListContextMenuOpening(object? sender, CancelEventArgs e)
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0)
            {
                e.Cancel = true;
                return;
            }

            var advancedFiltering = IsAdvancedFilteringEnabled;
            CtxFilterSeparator.IsVisible = advancedFiltering;
            CtxExcludeItem.IsVisible = advancedFiltering;
            CtxIncludeItem.IsVisible = advancedFiltering;

            var singleItem = selected.Count == 1;
            CtxMsiItem.IsEnabled = singleItem && !selected[0].BundleProviderKey.IsEmpty();

            foreach (var itemToDisable in new[]
                     {
                         CtxUninstallItem, CtxQuietUninstallItem, CtxCopyGuidItem, CtxCopyUninstallStringItem,
                         CtxOpenInstallLocationItem, CtxOpenUninstallerLocationItem, CtxOpenSourceLocationItem,
                         CtxOpenWebPageItem, CtxRunItem, CtxManualUninstallItem
                     })
                itemToDisable.IsEnabled = false;

            CtxRunItem.Items.Clear();
            foreach (var item in selected)
            {
                if (item.IsValid)
                {
                    if (item.UninstallPossible) CtxUninstallItem.IsEnabled = true;
                    if (item.QuietUninstallPossible) CtxQuietUninstallItem.IsEnabled = true;
                    CtxManualUninstallItem.IsEnabled = true;
                }

                if (singleItem)
                {
                    foreach (var executable in item.GetSortedExecutables())
                    {
                        if (!CtxRunItem.IsEnabled) CtxRunItem.IsEnabled = true;
                        var executablePath = executable;
                        var runItem = new MenuItem { Header = executablePath };
                        runItem.Click += (_, _) => StartProcessSafely(executablePath);
                        CtxRunItem.Items.Add(runItem);
                    }
                }

                if (item.IsRegistered) CtxManualUninstallItem.IsEnabled = true;
                if (!item.BundleProviderKey.IsEmpty()) CtxCopyGuidItem.IsEnabled = true;
                if (item.UninstallPossible)
                {
                    CtxCopyUninstallStringItem.IsEnabled = true;
                    CtxManualUninstallItem.IsEnabled = true;
                }

                if (item.InstallLocation.IsNotEmpty())
                {
                    CtxOpenInstallLocationItem.IsEnabled = true;
                    CtxManualUninstallItem.IsEnabled = true;
                }

                if (item.UninstallerLocation.IsNotEmpty())
                {
                    CtxOpenUninstallerLocationItem.IsEnabled = true;
                    CtxManualUninstallItem.IsEnabled = true;
                }

                if (item.InstallSource.IsNotEmpty()) CtxOpenSourceLocationItem.IsEnabled = true;
                if (item.AboutUrl.IsNotEmpty()) CtxOpenWebPageItem.IsEnabled = true;
            }

            CtxOpenExplorerItem.IsEnabled = CtxOpenInstallLocationItem.IsEnabled ||
                                           CtxOpenUninstallerLocationItem.IsEnabled ||
                                           CtxOpenSourceLocationItem.IsEnabled;
        }
    }
}
