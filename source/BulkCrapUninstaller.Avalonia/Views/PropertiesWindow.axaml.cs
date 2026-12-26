using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using Klocman.Extensions;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Views
{
    /// <summary>Avalonia port of Forms.Helpers.PropertiesWindow.</summary>
    public partial class PropertiesWindow : Window
    {
        public sealed class PropertyRowVm
        {
            public PropertyRowVm(string name, string value)
            {
                Name = name;
                Value = value;
            }

            public string Name { get; }
            public string Value { get; }
        }

        private readonly ObservableCollection<PropertyRowVm> _overview = new();
        private readonly ObservableCollection<PropertyRowVm> _fileInfo = new();
        private readonly ObservableCollection<PropertyRowVm> _registry = new();
        private readonly ObservableCollection<PropertyRowVm> _certificate = new();

        private IReadOnlyList<ApplicationUninstallerEntry> _entries = Array.Empty<ApplicationUninstallerEntry>();
        private ApplicationUninstallerEntry? _currentEntry;
        private bool _ready;

        public PropertiesWindow()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();
            OverviewList.ItemsSource = _overview;
            FileInfoList.ItemsSource = _fileInfo;
            RegistryList.ItemsSource = _registry;
            CertificateList.ItemsSource = _certificate;
            _ready = true;
        }

        public async Task ShowPropertiesAsync(IReadOnlyList<ApplicationUninstallerEntry> targets)
        {
            var entries = targets.OrderBy(x => x.DisplayName).ToList();
            if (entries.Count == 0) return;
            _entries = entries;
            _currentEntry = entries[0];

            if (entries.Count > 1)
            {
                AppHeading.IsVisible = false;
                AppsTabs.IsVisible = true;
                AppsTabs.Items.Clear();
                foreach (var entry in entries)
                    AppsTabs.Items.Add(new TabItem { Header = entry.DisplayName, Tag = entry });
                AppsTabs.SelectedIndex = 0;
            }
            else
            {
                AppHeading.IsVisible = true;
                AppsTabs.IsVisible = false;
                AppHeading.Text = entries[0].DisplayName;
                _currentEntry = entries[0];
            }

            _ready = false;
            PagesTabs.SelectedIndex = 0;
            _ready = true;
            RefreshCurrentPage();

            var owner = WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible && !ReferenceEquals(owner, this))
                await ShowDialog(owner);
            else
                Show();
        }

        public static async Task ShowPropertiesDialogAsync(Window? owner, IEnumerable<ApplicationUninstallerEntry> targets)
        {
            var window = new PropertiesWindow();
            await window.ShowPropertiesAsync(targets.ToList());
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            RefreshCurrentPage();
        }

        private InfoType CurrentInfoType => PagesTabs.SelectedIndex switch
        {
            1 => InfoType.FileInfo,
            2 => InfoType.Registry,
            3 => InfoType.Certificate,
            _ => InfoType.Overview
        };

        private ObservableCollection<PropertyRowVm> CurrentCollection => PagesTabs.SelectedIndex switch
        {
            1 => _fileInfo,
            2 => _registry,
            3 => _certificate,
            _ => _overview
        };

        private ListBox CurrentListBox => PagesTabs.SelectedIndex switch
        {
            1 => FileInfoList,
            2 => RegistryList,
            3 => CertificateList,
            _ => OverviewList
        };

        private void OnAppTabChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (!_ready) return;
            if (AppsTabs.SelectedItem is TabItem { Tag: ApplicationUninstallerEntry entry })
            {
                _currentEntry = entry;
                RefreshCurrentPage();
            }
        }

        private void OnPageTabChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (!_ready) return;
            RefreshCurrentPage();
        }

        private void RefreshCurrentPage()
        {
            if (_currentEntry == null) return;
            var type = CurrentInfoType;
            var collection = CurrentCollection;
            collection.Clear();

            try
            {
                var table = AppPropertiesGatherer.GetInfo(_currentEntry, type);
                SetHeaders(type, table);
                foreach (DataRow row in table.Rows)
                {
                    var name = table.Columns.Count > 0 ? row[0]?.ToString() ?? string.Empty : string.Empty;
                    var value = table.Columns.Count > 1 ? row[1]?.ToString() ?? string.Empty : string.Empty;
                    collection.Add(new PropertyRowVm(name, value));
                }
            }
            catch (Exception ex)
            {
                collection.Add(new PropertyRowVm("Error", ex.Message));
            }
        }

        private void SetHeaders(InfoType type, DataTable table)
        {
            var col1 = table.Columns.Count > 0 ? table.Columns[0].ColumnName : string.Empty;
            var col2 = table.Columns.Count > 1 ? table.Columns[1].ColumnName : string.Empty;
            switch (type)
            {
                case InfoType.Overview:
                    OverviewCol1Header.Text = col1;
                    OverviewCol2Header.Text = col2;
                    break;
                case InfoType.FileInfo:
                    FileInfoCol1Header.Text = col1;
                    FileInfoCol2Header.Text = col2;
                    break;
                case InfoType.Registry:
                    RegistryCol1Header.Text = col1;
                    RegistryCol2Header.Text = col2;
                    break;
                case InfoType.Certificate:
                    CertificateCol1Header.Text = col1;
                    CertificateCol2Header.Text = col2;
                    break;
            }
        }

        private string BuildClipboardText()
        {
            var listBox = CurrentListBox;
            var rows = (listBox.SelectedItems?.OfType<PropertyRowVm>().ToList() ?? new List<PropertyRowVm>());
            if (rows.Count == 0)
                rows = CurrentCollection.ToList();
            return string.Join(Environment.NewLine, rows.Select(x => x.Name + "\t" + x.Value));
        }

        private async void OnCopyClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard != null)
                    await clipboard.SetTextAsync(BuildClipboardText());
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private async void OnSaveClick(object? sender, RoutedEventArgs e)
        {
            try
            {
                var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (storage == null) return;
                var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Save properties",
                    SuggestedFileName = "Properties.txt",
                    DefaultExtension = "txt",
                    FileTypeChoices = new[] { new FilePickerFileType("Text file") { Patterns = new[] { "*.txt" } }, FilePickerFileTypes.All }
                });
                var path = file?.TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) return;
                File.WriteAllText(path, BuildClipboardText());
            }
            catch (Exception ex)
            {
                await MessageBoxes.ExportFailedAsync(ex.Message, this);
            }
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }
    }
}
