using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BulkCrapUninstaller.Avalonia.Models;
using BulkCrapUninstaller.Properties;
using ColumnDefinition = BulkCrapUninstaller.Avalonia.Models.ColumnDefinition;

namespace BulkCrapUninstaller.Avalonia.Controls
{
    /// <summary>
    ///     The main application table: sortable header row, grouped/virtualized list of <see cref="UninstallerRow" />
    ///     and the cell templates. Replaces the ObjectListView of the original frontend.
    /// </summary>
    public partial class UninstallerTableView : UserControl
    {
        public UninstallerTableView()
        {
            InitializeComponent();
            RowsList.ItemsSource = DisplayItems;
            HeaderItems.ItemsSource = VisibleColumns;
            // Tunnel handler so cell clicks (rating, right-click row activation) can be processed before ListBox selection logic.
            RowsList.AddHandler(PointerPressedEvent, OnRowsPointerPressedTunnel, RoutingStrategies.Tunnel);
        }

        public ObservableCollection<object> DisplayItems { get; } = new();
        public ObservableCollection<ColumnDefinition> VisibleColumns { get; } = new();

        /// <summary>Raised when the user clicks a column header.</summary>
        public event EventHandler<ColumnDefinition>? SortRequested;

        /// <summary>Raised on right click on a column header (column menu: chooser, reorder, autosize).</summary>
        public event EventHandler<HeaderMenuEventArgs>? HeaderMenuRequested;

        /// <summary>Raised when the visual row selection changed.</summary>
        public event EventHandler? VisualSelectionChanged;

        /// <summary>Raised when the rating cell of a row was clicked.</summary>
        public event EventHandler<UninstallerRow>? RatingClicked;

        /// <summary>Raised when a row was double clicked / activated.</summary>
        public event EventHandler<UninstallerRow>? RowDoubleClicked;

        public Control RowsControl => RowsList;

        /// <summary>Context menu shown for the application rows (set from XAML so it stays in the logical tree).</summary>
        public ContextMenu? RowsContextMenu
        {
            get => RowsList.ContextMenu;
            set => RowsList.ContextMenu = value;
        }

        public sealed class HeaderMenuEventArgs : EventArgs
        {
            public HeaderMenuEventArgs(ColumnDefinition column, Control target)
            {
                Column = column;
                Target = target;
            }

            public ColumnDefinition Column { get; }
            public Control Target { get; }
        }

        public void SetColumns(IEnumerable<ColumnDefinition> visibleColumns)
        {
            VisibleColumns.Clear();
            foreach (var column in visibleColumns)
                VisibleColumns.Add(column);
            HorizontalScroller.Offset = new Vector(0, HorizontalScroller.Offset.Y);
        }

        public void SetDisplayItems(IEnumerable<object> items)
        {
            DisplayItems.Clear();
            foreach (var item in items)
                DisplayItems.Add(item);
        }

        public void SetEmptyMessage(string? message)
        {
            EmptyMessage.Text = message ?? string.Empty;
            EmptyMessage.IsVisible = !string.IsNullOrEmpty(message);
        }

        public IReadOnlyList<UninstallerRow> GetVisualSelection()
        {
            return RowsList.SelectedItems?.OfType<UninstallerRow>().ToList() ?? new List<UninstallerRow>();
        }

        public void SetVisualSelection(IEnumerable<UninstallerRow> rows, bool scrollToFirst = false)
        {
            var list = rows.Where(x => DisplayItems.Contains(x)).ToList();
            RowsList.SelectedItems?.Clear();
            if (RowsList.SelectedItems != null)
            {
                foreach (var row in list)
                    RowsList.SelectedItems.Add(row);
            }

            if (scrollToFirst && list.Count > 0)
                RowsList.ScrollIntoView(list[0]);
        }

        public void ScrollToRow(UninstallerRow row)
        {
            if (DisplayItems.Contains(row))
                RowsList.ScrollIntoView(row);
        }

        internal void RefreshSelectionState()
        {
            RowsList.InvalidateMeasure();
        }

        private static T? FindDataContext<T>(object? source) where T : class
        {
            var current = source as StyledElement;
            while (current != null)
            {
                if (current is Control && current.DataContext is T match)
                    return match;

                StyledElement? next = null;
                if (current is Visual visual)
                    next = visual.GetVisualParent() as StyledElement;
                next ??= current.Parent as StyledElement;
                if (ReferenceEquals(next, current)) break;
                current = next;
            }

            return null;
        }

        private static ListBoxItem? FindListBoxItem(object? source)
        {
            var current = source as StyledElement;
            while (current != null)
            {
                if (current is ListBoxItem item) return item;
                current = (current as Visual)?.GetVisualParent() as StyledElement ?? current.Parent as StyledElement;
            }

            return null;
        }

        private void OnRowsPointerPressedTunnel(object? sender, PointerPressedEventArgs e)
        {
            var point = e.GetCurrentPoint(RowsList);
            var properties = point.Properties;

            if (properties.IsLeftButtonPressed)
            {
                var ratingCell = FindDataContext<RatingCellViewModel>(e.Source);
                if (ratingCell != null)
                {
                    RatingClicked?.Invoke(this, ratingCell.Row);
                    e.Handled = true;
                }

                return;
            }

            if (properties.IsRightButtonPressed)
            {
                var item = FindListBoxItem(e.Source);
                if (item?.DataContext is not UninstallerRow row) return;

                // Right-clicking a row that is not part of the current selection selects it first (same as ObjectListView).
                if (RowsList.SelectedItems == null || !RowsList.SelectedItems.Contains(row))
                {
                    RowsList.SelectedItems?.Clear();
                    RowsList.SelectedItems?.Add(row);
                }

                if (Settings.Default.UninstallerListUseCheckboxes && !row.IsChecked)
                    row.IsChecked = true;
            }
        }

        private void OnHeaderClick(object? sender, RoutedEventArgs e)
        {
            if (sender is Button { DataContext: ColumnDefinition column })
                SortRequested?.Invoke(this, column);
        }

        private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (sender is not Control control || control.DataContext is not ColumnDefinition column) return;
            if (!e.GetCurrentPoint(control).Properties.IsRightButtonPressed) return;
            HeaderMenuRequested?.Invoke(this, new HeaderMenuEventArgs(column, control));
            e.Handled = true;
        }

        private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            VisualSelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void OnRowsDoubleTapped(object? sender, TappedEventArgs e)
        {
            var row = FindDataContext<UninstallerRow>(e.Source);
            if (row == null && RowsList.SelectedItems?.OfType<UninstallerRow>().FirstOrDefault() is { } first)
                row = first;
            if (row != null)
                RowDoubleClicked?.Invoke(this, row);
        }
    }
}
