using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Models;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstaller.Avalonia.Controls
{
    /// <summary>
    ///     Avalonia port of Controls.Settings.AdvancedFilters + UninstallTools.Controls.UninstallListEditor: editing,
    ///     loading and saving of Uninstall Lists (advanced filtering).
    /// </summary>
    public partial class UninstallListEditorControl : UserControl
    {
        private sealed class TypeItem
        {
            public TypeItem(bool exclude, string display)
            {
                Exclude = exclude;
                Display = display;
            }

            public bool Exclude { get; }
            public string Display { get; }
            public override string ToString() => Display;
        }

        private sealed class FilterViewModel : INotifyPropertyChanged
        {
            public FilterViewModel(Filter filter)
            {
                Filter = filter;
            }

            public Filter Filter { get; }
            public string Name => Filter.Name;
            public string TypeText => Filter.ExcludeToString(Filter.Exclude);
            public string CountText => "(" + Filter.ComparisonEntries.Count + ")";

            public event PropertyChangedEventHandler? PropertyChanged;

            public void Refresh()
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            }
        }

        private readonly TypeItem[] _typeItems =
        {
            new(false, Filter.ExcludeToString(false)),
            new(true, Filter.ExcludeToString(true))
        };

        private UninstallList? _currentList;
        private string _currentListFileName = string.Empty;
        private bool _isDirty;
        private bool _suppress;

        public UninstallListEditorControl()
        {
            InitializeComponent();

            FilterTypeBox.ItemsSource = _typeItems;
            ConditionEditor.ShowAsSearch = false;
            ConditionEditor.ConditionChanged += OnConditionEditorChanged;

            UpdateEnabledState();
        }

        public static string DefaultUninstallListPath =>
            Path.Combine(Program.AssemblyLocation.FullName, AppInfo.DefaultUninstallListFilename);

        public event EventHandler? CurrentListChanged;
        public event EventHandler? FiltersChanged;
        public event EventHandler? UnsavedChangesChanged;
        public event EventHandler? FileNameChanged;

        public Func<IEnumerable<ApplicationUninstallerEntry>>? SelectedEntryGetter { get; set; }

        public UninstallList? CurrentList
        {
            get => _currentList;
            set
            {
                _currentList = value;
                UnsavedChanges = false;
                PopulateList();
                UpdateEnabledState();
                CurrentListChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public string CurrentListFileName
        {
            get => _currentListFileName;
            private set
            {
                value ??= string.Empty;
                if (_currentListFileName == value) return;
                _currentListFileName = value;
                FileNameChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool UnsavedChanges
        {
            get => _isDirty;
            private set
            {
                if (_isDirty == value) return;
                _isDirty = value;
                UnsavedChangesChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>True when there are unsaved edits (filters changed after loading) in an active list.</summary>
        public bool HasUnsavedEdits => UnsavedChanges && _currentList != null;

        private Window? OwnerWindow => TopLevel.GetTopLevel(this) as Window;

        /// <summary>Refreshes the status line and default-list button state after the file name changed.</summary>
        public void RefreshFileNameDisplaySafe()
        {
            if (_currentList == null)
            {
                StatusText.Text = "No list loaded";
                return;
            }

            StatusText.Text = string.IsNullOrEmpty(CurrentListFileName)
                ? "Unsaved list"
                : Path.GetFileName(CurrentListFileName);
            DeleteDefaultButton.IsEnabled = File.Exists(DefaultUninstallListPath);
        }

        private void UpdateEnabledState()
        {
            var enabled = _currentList != null;
            FiltersList.IsEnabled = enabled;
            AddFilterButton.IsEnabled = enabled;
            RemoveFilterButton.IsEnabled = enabled;
            ImportFilterButton.IsEnabled = enabled;
            AddSelectedButton.IsEnabled = enabled;
            FilterEditorPanel.IsEnabled = enabled;
            DeleteDefaultButton.IsEnabled = File.Exists(DefaultUninstallListPath);
            SaveButton.IsEnabled = enabled;
            SaveDefaultButton.IsEnabled = enabled;
            BasicFiltersButton.IsEnabled = enabled;
            StatusText.Text = enabled
                ? (string.IsNullOrEmpty(CurrentListFileName) ? "Unsaved list" : Path.GetFileName(CurrentListFileName))
                : "No list loaded";
        }

        private FilterViewModel? SelectedFilter => FiltersList.SelectedItem as FilterViewModel;

        private FilterCondition? SelectedCondition => ConditionsList.SelectedItem as FilterCondition;

        // ---------------------------------------------------------------------
        // List population / selection
        // ---------------------------------------------------------------------

        public void PopulateList()
        {
            _suppress = true;
            try
            {
                FiltersList.ItemsSource = null;
                ConditionsList.ItemsSource = null;
                FilterNameBox.Text = string.Empty;
                FilterTypeBox.SelectedIndex = -1;
                ConditionEditor.TargetFilterCondition = null;
                SelectedConditionOrNull = null;

                if (_currentList == null)
                {
                    FiltersList.ItemsSource = null;
                    return;
                }

                FiltersList.ItemsSource = _currentList.Filters.Select(x => new FilterViewModel(x)).ToList();
                FiltersList.SelectedIndex = -1;
                FilterEditorPanel.IsEnabled = false;
            }
            finally
            {
                _suppress = false;
            }

            UpdateEnabledState();
        }

        private FilterCondition? SelectedConditionOrNull;

        /// <summary>Refreshes the list rows and editor state without marking the list as changed.</summary>
        public void RepopulateList()
        {
            var selectedFilter = SelectedFilter?.Filter;
            PopulateList();
            if (selectedFilter != null && _currentList != null)
            {
                var match = FiltersList.ItemsSource?.Cast<FilterViewModel>().FirstOrDefault(x => ReferenceEquals(x.Filter, selectedFilter));
                if (match != null)
                    FiltersList.SelectedItem = match;
            }
        }

        private void OnFilterSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;
            _suppress = true;
            try
            {
                var selection = SelectedFilter?.Filter;
                if (selection == null)
                {
                    FilterEditorPanel.IsEnabled = false;
                    ConditionEditor.TargetFilterCondition = null;
                    return;
                }

                FilterEditorPanel.IsEnabled = true;
                FilterNameBox.Text = selection.Name ?? string.Empty;
                FilterTypeBox.SelectedIndex = selection.Exclude ? 1 : 0;

                var conditions = selection.ComparisonEntries.AsEnumerable().Reverse().ToList();
                ConditionsList.ItemsSource = conditions;
                ConditionsList.SelectedIndex = -1;
                SelectedConditionOrNull = null;
                ConditionEditor.TargetFilterCondition = null;
            }
            finally
            {
                _suppress = false;
            }
        }

        private void OnConditionSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;
            ApplyConditionSelection();
        }

        private void ApplyConditionSelection()
        {
            var condition = SelectedCondition;
            SelectedConditionOrNull = condition;
            ConditionEditor.TargetFilterCondition = condition;
            RemoveConditionButton.IsEnabled = condition != null;
        }

        private void OnConditionEditorChanged(object? sender, EventArgs e)
        {
            var filter = SelectedFilter?.Filter;
            if (filter == null) return;
            SelectedFilter?.Refresh();
            NotifyUserModified();
        }

        private void NotifyUserModified()
        {
            if (_suppress) return;
            UnsavedChanges = true;
            FiltersChanged?.Invoke(this, EventArgs.Empty);
        }

        private void RefreshSelectedFilterRow()
        {
            var selected = SelectedFilter;
            selected?.Refresh();
        }

        // ---------------------------------------------------------------------
        // Filter / condition editing
        // ---------------------------------------------------------------------

        private void OnFilterNameChanged(object? sender, TextChangedEventArgs e)
        {
            if (_suppress) return;
            var selection = SelectedFilter?.Filter;
            if (selection == null) return;
            selection.Name = FilterNameBox.Text ?? string.Empty;
            RefreshSelectedFilterRow();
            NotifyUserModified();
        }

        private void OnFilterTypeChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;
            var selection = SelectedFilter?.Filter;
            if (selection == null || FilterTypeBox.SelectedItem is not TypeItem item) return;
            selection.Exclude = item.Exclude;
            RefreshSelectedFilterRow();
            NotifyUserModified();
        }

        private void OnAddFilterClick(object? sender, RoutedEventArgs e)
        {
            if (_currentList == null) return;
            try
            {
                var newItem = new Filter("New filter", "New filter");
                _currentList.Add(newItem);
                PopulateList();
                var match = FiltersList.ItemsSource?.Cast<FilterViewModel>().FirstOrDefault(x => ReferenceEquals(x.Filter, newItem));
                if (match != null)
                    FiltersList.SelectedItem = match;
                NotifyUserModified();
            }
            catch (Exception ex)
            {
                _ = MessageBoxes.GenericErrorAsync(OwnerWindow, ex);
            }
        }

        private void OnRemoveFilterClick(object? sender, RoutedEventArgs e)
        {
            var item = SelectedFilter;
            if (item == null || _currentList == null) return;
            _currentList.Filters.Remove(item.Filter);
            PopulateList();
            NotifyUserModified();
        }

        private async void OnImportFilterClick(object? sender, RoutedEventArgs e)
        {
            if (_currentList == null) return;
            try
            {
                var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (storage == null) return;
                var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Import filters",
                    AllowMultiple = false,
                    FileTypeFilter = new[] { CreateBculFileType(), FilePickerFileTypes.All }
                });
                var path = files.FirstOrDefault()?.TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) return;
                _currentList.AddItems(UninstallList.ReadFromFile(path).Filters);
                PopulateList();
                NotifyUserModified();
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(OwnerWindow, ex);
            }
        }

        private void OnAddSelectedClick(object? sender, RoutedEventArgs e)
        {
            if (_currentList == null || SelectedEntryGetter == null) return;
            var entries = SelectedEntryGetter().ToList();
            if (entries.Count == 0) return;
            var filters = entries.Select(x => new Filter(x.DisplayName, false,
                new FilterCondition(x.DisplayName, ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.DisplayName))));
            _currentList.AddItems(filters);
            PopulateList();
            NotifyUserModified();
        }

        public void AddFiltersFromEntries(IEnumerable<ApplicationUninstallerEntry> entries, bool exclude)
        {
            if (_currentList == null) return;
            var selectedUninstallers = entries.ToList();
            var filters = _currentList.Filters;
            var existingFilters = filters.Where(x => selectedUninstallers.Any(y => x.Name == y.DisplayName)).ToList();
            foreach (var existing in existingFilters)
                filters.Remove(existing);
            filters.AddRange(selectedUninstallers.Select(x => new Filter(x.DisplayName, exclude,
                new FilterCondition(x.DisplayName, ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.DisplayName)))));
            RepopulateList();
            NotifyUserModified();
        }

        private void OnAddConditionClick(object? sender, RoutedEventArgs e)
        {
            var filter = SelectedFilter?.Filter;
            if (filter == null) return;
            var condition = new FilterCondition();
            filter.ComparisonEntries.Add(condition);
            var conditions = filter.ComparisonEntries.AsEnumerable().Reverse().ToList();
            _suppress = true;
            ConditionsList.ItemsSource = conditions;
            ConditionsList.SelectedItem = condition;
            _suppress = false;
            ApplyConditionSelection();
            RefreshSelectedFilterRow();
            NotifyUserModified();
        }

        private void OnRemoveConditionClick(object? sender, RoutedEventArgs e)
        {
            var filter = SelectedFilter?.Filter;
            var condition = SelectedCondition;
            if (filter == null || condition == null) return;
            ConditionEditor.TargetFilterCondition = null;
            filter.ComparisonEntries.Remove(condition);
            var conditions = filter.ComparisonEntries.AsEnumerable().Reverse().ToList();
            _suppress = true;
            ConditionsList.ItemsSource = conditions;
            ConditionsList.SelectedIndex = -1;
            _suppress = false;
            SelectedConditionOrNull = null;
            RemoveConditionButton.IsEnabled = false;
            RefreshSelectedFilterRow();
            NotifyUserModified();
        }

        // ---------------------------------------------------------------------
        // Loading / saving (advanced filtering entry points)
        // ---------------------------------------------------------------------

        private static FilePickerFileType CreateBculFileType()
        {
            return new FilePickerFileType("BCU Uninstall List") { Patterns = new[] { "*.bcul" } };
        }

        /// <summary>Loads a list object directly (e.g. generated from the current basic filter).</summary>
        public void LoadUninstallList(UninstallList list)
        {
            CurrentListFileName = string.Empty;
            CurrentList = list;
        }

        /// <summary>Loads a list file, showing the same error dialogs as the original frontend.</summary>
        public bool LoadUninstallList(string fileName)
        {
            try
            {
                var result = UninstallList.ReadFromFile(fileName);
                CurrentListFileName = fileName;
                CurrentList = result;
                UnsavedChanges = false;
                return true;
            }
            catch (SecurityException ex)
            {
                _ = MessageBoxes.GenericErrorAsync(OwnerWindow, ex);
            }
            catch (Exception ex)
            {
                _ = MessageBoxes.OpenUninstallListErrorAsync(Localisable.MessageBoxes_Error_details + ex.Message, OwnerWindow);
            }

            return false;
        }

        public async Task<bool> AskToSaveUnsavedAsync()
        {
            if (!UnsavedChanges || _currentList == null)
                return true;

            switch (await MessageBoxes.AskToSaveUninstallListAsync(OwnerWindow))
            {
                case MessageBoxes.PressedButton.Cancel:
                    return false;
                case MessageBoxes.PressedButton.Yes:
                    return await SaveAsync(false);
                case MessageBoxes.PressedButton.No:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Shows the open-file picker (after offering to save unsaved changes).</summary>
        public async Task OpenListAsync()
        {
            if (!await AskToSaveUnsavedAsync()) return;
            var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storage == null) return;

            var options = new FilePickerOpenOptions
            {
                Title = "Open Uninstall List",
                AllowMultiple = false,
                FileTypeFilter = new[] { CreateBculFileType(), FilePickerFileTypes.All }
            };

            if (!string.IsNullOrEmpty(CurrentListFileName))
            {
                try
                {
                    var dir = Path.GetDirectoryName(CurrentListFileName);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        options.SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(dir);
                }
                catch
                {
                    // ignored
                }
            }

            var files = await storage.OpenFilePickerAsync(options);
            var path = files.FirstOrDefault()?.TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
                LoadUninstallList(path);
        }

        private bool _userPicked;

        /// <summary>
        ///     Saves the current list. When <paramref name="saveAs" /> is false and the list has a file name the file is
        ///     overwritten directly, otherwise the save-file picker is shown. Returns false if the user cancelled.
        /// </summary>
        public async Task<bool> SaveAsync(bool saveAs)
        {
            if (_currentList == null) return false;

            if (!saveAs && !string.IsNullOrEmpty(CurrentListFileName))
            {
                try
                {
                    _currentList.SaveToFile(CurrentListFileName);
                    UnsavedChanges = false;
                    _userPicked = true;
                    return true;
                }
                catch (Exception ex)
                {
                    await MessageBoxes.GenericErrorAsync(OwnerWindow, ex);
                    return false;
                }
            }

            var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storage == null) return false;

            var options = new FilePickerSaveOptions
            {
                Title = "Save Uninstall List",
                SuggestedFileName = string.IsNullOrEmpty(CurrentListFileName) ? "MyUninstallList.bcul" : Path.GetFileName(CurrentListFileName),
                DefaultExtension = "bcul",
                ShowOverwritePrompt = true,
                FileTypeChoices = new[] { CreateBculFileType() }
            };
            if (!string.IsNullOrEmpty(CurrentListFileName))
            {
                try
                {
                    var dir = Path.GetDirectoryName(CurrentListFileName);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        options.SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(dir);
                }
                catch
                {
                    // ignored
                }
            }

            var file = await storage.SaveFilePickerAsync(options);
            var path = file?.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return false;

            try
            {
                _currentList.SaveToFile(path);
                CurrentListFileName = path;
                UnsavedChanges = false;
                _userPicked = true;
                UpdateEnabledState();
                return true;
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(OwnerWindow, ex);
                return false;
            }
        }

        public async Task SaveAsDefaultAsync()
        {
            if (_currentList == null) return;
            try
            {
                _currentList.SaveToFile(DefaultUninstallListPath);
                CurrentListFileName = DefaultUninstallListPath;
                UnsavedChanges = false;
                UpdateEnabledState();
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(OwnerWindow, ex);
            }
        }

        public async Task DeleteDefaultAsync()
        {
            try
            {
                File.Delete(DefaultUninstallListPath);
                UpdateEnabledState();
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(OwnerWindow, ex);
            }
        }

        // ---------------------------------------------------------------------
        // Button handlers
        // ---------------------------------------------------------------------

        private async void OnOpenClick(object? sender, RoutedEventArgs e) => await OpenListAsync();

        private async void OnSaveClick(object? sender, RoutedEventArgs e)
        {
            // The Save button behaves as "Save As" when the list has no file name yet, otherwise saves in place.
            await SaveAsync(false);
        }

        private async void OnSaveDefaultClick(object? sender, RoutedEventArgs e) => await SaveAsDefaultAsync();

        private async void OnDeleteDefaultClick(object? sender, RoutedEventArgs e) => await DeleteDefaultAsync();

        private async void OnBasicFiltersClick(object? sender, RoutedEventArgs e)
        {
            if (!await AskToSaveUnsavedAsync()) return;
            CurrentList = null;
        }
    }
}
