using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Models
{
    public enum ColumnId
    {
        DisplayName,
        Rating,
        Publisher,
        DisplayVersion,
        InstallDate,
        Size,
        Startup,
        Is64,
        UninstallString,
        QuietUninstallString,
        InstallSource,
        InstallLocation,
        UninstallerKind,
        SystemComponent,
        Integrity,
        Certificate,
        Protected,
        RegistryKeyName,
        Guid,
        About,
        CustomNote
    }

    /// <summary>
    ///     Describes one column of the application list (header, width, visibility, sorting and grouping logic).
    ///     Mirrors the column setup of the WinForms ObjectListView implementation.
    /// </summary>
    public sealed class ColumnDefinition : INotifyPropertyChanged
    {
        private bool _visible = true;
        private double _width;
        private string _sortGlyph = string.Empty;

        public ColumnDefinition(ColumnId id, string header, double defaultWidth)
        {
            Id = id;
            Header = header;
            DefaultWidth = defaultWidth;
            _width = defaultWidth;
        }

        public ColumnId Id { get; }
        public string Header { get; }
        public double DefaultWidth { get; }
        public bool IsHideable { get; init; } = true;

        public Func<ApplicationUninstallerEntry, string>? GroupKey { get; init; }
        public Func<string, string>? GroupTitle { get; init; }
        public Comparison<ApplicationUninstallerEntry>? Compare { get; init; }

        public double Width
        {
            get => _width;
            set
            {
                if (Math.Abs(_width - value) > 0.01 && value >= 24)
                {
                    _width = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool Visible
        {
            get => _visible;
            set
            {
                if (_visible != value)
                {
                    _visible = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Sort indicator shown in the column header (empty, ▲ or ▼).</summary>
        public string SortGlyph
        {
            get => _sortGlyph;
            set
            {
                if (_sortGlyph != value)
                {
                    _sortGlyph = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>Header row item placed between groups of applications.</summary>
    public sealed class GroupHeader
    {
        public GroupHeader(string title, int count)
        {
            Title = title;
            Count = count;
        }

        public string Title { get; }
        public int Count { get; }
        public string CountText => $"({Count})";
    }
}
