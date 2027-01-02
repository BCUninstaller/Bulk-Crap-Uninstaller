using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Klocman.Localising;
using UninstallTools.Lists;

namespace BulkCrapUninstaller.Avalonia.Controls
{
    /// <summary>
    ///     Avalonia port of UninstallTools.Controls.FilterEditor. Binds to a FilterCondition and raises
    ///     ConditionChanged whenever the user edits any part of it. Can be switched between the main search box and
    ///     the advanced filter condition editor.
    /// </summary>
    public partial class FilterEditorControl : UserControl
    {
        private sealed class Item<T>
        {
            public Item(T value, string display)
            {
                Value = value;
                Display = display;
            }

            public T Value { get; }
            public string Display { get; }
            public override string ToString() => Display;
        }

        private static readonly List<ComparisonTargetInfo> PropertyTargets =
            ComparisonTargetInfo.ComparisonTargets.OrderBy(x => x.DisplayName).ToList();

        private readonly Item<ComparisonMethod>[] _methodItems;
        private readonly Item<ComparisonTargetInfo>[] _targetItems;

        private FilterCondition? _condition;
        private bool _suppress;

        public FilterEditorControl()
        {
            InitializeComponent();

            _methodItems = Enum.GetValues(typeof(ComparisonMethod)).Cast<ComparisonMethod>()
                .Select(x => new Item<ComparisonMethod>(x, x.GetLocalisedName())).ToArray();
            MethodBox.ItemsSource = _methodItems;

            var targets = new List<Item<ComparisonTargetInfo>>
            {
                new(ComparisonTargetInfo.AllTargetComparison, ComparisonTargetInfo.AllTargetComparison.DisplayName)
            };
            targets.AddRange(PropertyTargets.Select(x => new Item<ComparisonTargetInfo>(x, x.DisplayName)));
            _targetItems = targets.ToArray();
            TargetBox.ItemsSource = _targetItems;

            _suppress = true;
            MethodBox.SelectedIndex = 0;
            TargetBox.SelectedIndex = 0;
            _suppress = false;

            UpdateEnabledState();
        }

        /// <summary>Raised after any part of the edited condition changed because of a user action or Search().</summary>
        public event EventHandler? ConditionChanged;

        /// <summary>
        ///     True: shows the single search box (main window). False: shows the full filter condition editor.
        /// </summary>
        public bool ShowAsSearch
        {
            get => SearchBox.IsVisible;
            set
            {
                SearchBox.IsVisible = value;
                SearchBox.IsEnabled = value;
                ConditionPanel.IsVisible = !value;
            }
        }

        public FilterCondition? TargetFilterCondition
        {
            get => _condition;
            set
            {
                _condition = value;
                RefreshEditor();
            }
        }

        public void RefreshEditor()
        {
            _suppress = true;
            try
            {
                if (_condition == null)
                {
                    SearchBox.Text = string.Empty;
                    FilterTextBox.Text = string.Empty;
                    InvertCheck.IsChecked = false;
                    MethodBox.SelectedIndex = 0;
                    TargetBox.SelectedIndex = 0;
                    UpdateEnabledState();
                    return;
                }

                var methodIndex = Array.FindIndex(_methodItems, x => x.Value == _condition.ComparisonMethod);
                MethodBox.SelectedIndex = methodIndex >= 0 ? methodIndex : 0;

                if (string.IsNullOrEmpty(_condition.TargetPropertyId))
                {
                    TargetBox.SelectedIndex = 0;
                }
                else
                {
                    var targetIndex = Array.FindIndex(_targetItems,
                        x => string.Equals(x.Value.Id, _condition.TargetPropertyId, StringComparison.OrdinalIgnoreCase));
                    TargetBox.SelectedIndex = Math.Max(0, targetIndex);
                }

                var text = _condition.FilterText ?? string.Empty;
                if (SearchBox.Text != text) SearchBox.Text = text;
                if (FilterTextBox.Text != text) FilterTextBox.Text = text;
                if (InvertCheck.IsChecked != _condition.InvertResults) InvertCheck.IsChecked = _condition.InvertResults;
                UpdateEnabledState();
            }
            finally
            {
                _suppress = false;
            }
        }

        private void UpdateEnabledState()
        {
            var enabled = _condition != null;
            SearchBox.IsEnabled = enabled && ShowAsSearch;
            FilterTextBox.IsEnabled = enabled;
            MethodBox.IsEnabled = enabled;
            TargetBox.IsEnabled = enabled;
            InvertCheck.IsEnabled = enabled;
        }

        public void FocusSearchbox()
        {
            if (SearchBox.IsVisible)
                SearchBox.Focus();
            else
                FilterTextBox.Focus();
        }

        /// <summary>Programmatically sets the condition (used by quick filters) and notifies listeners.</summary>
        public void Search(string? searchStr, ComparisonMethod method, string? targetPropertyName = null, bool negate = false)
        {
            if (_condition == null) return;
            _condition.ComparisonMethod = method;
            _condition.InvertResults = negate;
            _condition.FilterText = searchStr ?? string.Empty;
            _condition.TargetPropertyId = targetPropertyName ?? string.Empty;
            RefreshEditor();
            ConditionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void RaiseChanged()
        {
            if (!_suppress && _condition != null)
                ConditionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_suppress || _condition == null) return;
            var text = SearchBox.Text ?? string.Empty;
            if (_condition.FilterText == text) return;
            _condition.FilterText = text;
            _suppress = true;
            if (FilterTextBox.Text != text) FilterTextBox.Text = text;
            _suppress = false;
            RaiseChanged();
        }

        private void OnFilterTextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_suppress || _condition == null) return;
            var text = FilterTextBox.Text ?? string.Empty;
            if (_condition.FilterText == text) return;
            _condition.FilterText = text;
            _suppress = true;
            if (SearchBox.Text != text) SearchBox.Text = text;
            _suppress = false;
            RaiseChanged();
        }

        private void OnMethodChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppress || _condition == null) return;
            if (MethodBox.SelectedItem is not Item<ComparisonMethod> item || _condition.ComparisonMethod == item.Value) return;
            _condition.ComparisonMethod = item.Value;
            RaiseChanged();
        }

        private void OnInvertChanged(object? sender, RoutedEventArgs e)
        {
            if (_suppress || _condition == null) return;
            var value = InvertCheck.IsChecked == true;
            if (_condition.InvertResults == value) return;
            _condition.InvertResults = value;
            RaiseChanged();
        }

        private void OnTargetChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppress || _condition == null) return;
            if (TargetBox.SelectedItem is not Item<ComparisonTargetInfo> item) return;
            var newId = item.Value.Id ?? string.Empty;
            if (string.Equals(_condition.TargetPropertyId ?? string.Empty, newId, StringComparison.Ordinal))
                return;
            _condition.TargetPropertyId = newId;
            RaiseChanged();
        }
    }
}
