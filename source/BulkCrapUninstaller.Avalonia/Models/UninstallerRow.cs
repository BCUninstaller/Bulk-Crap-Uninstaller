using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Functions.Ratings;
using BulkCrapUninstaller.Properties;
using Klocman.Extensions;
using Klocman.Localising;
using Klocman.Resources;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Models
{
    public abstract class CellViewModel : INotifyPropertyChanged
    {
        protected CellViewModel(UninstallerRow row, ColumnDefinition column)
        {
            Row = row;
            Column = column;
        }

        public UninstallerRow Row { get; }
        public ColumnDefinition Column { get; }

        public event PropertyChangedEventHandler? PropertyChanged;

        public abstract void Refresh();

        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        protected void RaiseAll()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    /// <summary>Cell of the "Name" column: checkbox (optional), icon and display name.</summary>
    public sealed class NameCellViewModel : CellViewModel
    {
        private Bitmap? _icon;
        private string _displayName = string.Empty;
        private bool _showCheckBox;
        private bool _hasCustomNote;
        private string? _customNote;

        public NameCellViewModel(UninstallerRow row, ColumnDefinition column) : base(row, column)
        {
            Refresh();
        }

        public Bitmap? Icon
        {
            get => _icon;
            private set { _icon = value; OnPropertyChanged(); }
        }

        public string DisplayName
        {
            get => _displayName;
            private set { _displayName = value; OnPropertyChanged(); OnPropertyChanged(nameof(Tooltip)); }
        }

        public string Tooltip
        {
            get
            {
                var name = _displayName;
                if (!string.IsNullOrEmpty(_customNote))
                    name += Environment.NewLine + "Note: " + _customNote;
                return name;
            }
        }

        public bool ShowCheckBox
        {
            get => _showCheckBox;
            private set { _showCheckBox = value; OnPropertyChanged(); }
        }

        public bool HasCustomNote
        {
            get => _hasCustomNote;
            private set { _hasCustomNote = value; OnPropertyChanged(); }
        }

        public bool IsChecked
        {
            get => Row.IsChecked;
            set
            {
                if (Row.IsChecked == value) return;
                Row.IsChecked = value;
                OnPropertyChanged();
            }
        }

        public override void Refresh()
        {
            Icon = IconService.GetIcon(Row.Entry);
            DisplayName = Row.Entry.DisplayName ?? string.Empty;
            _customNote = Row.Entry.CustomNote;
            HasCustomNote = !string.IsNullOrEmpty(_customNote);
            ShowCheckBox = Settings.Default.UninstallerListUseCheckboxes;
            OnPropertyChanged(nameof(IsChecked));
            RaiseAll();
        }

        internal void NotifyCheckedChanged()
        {
            OnPropertyChanged(nameof(IsChecked));
        }
    }

    public sealed class TextCellViewModel : CellViewModel
    {
        public static readonly IBrush RowTextBrush = new SolidColorBrush(Color.Parse("#E4E4EA"));
        private string _text = string.Empty;
        private bool _isRightAligned;
        private bool _isMuted;
        private bool _isBold;

        public global::Avalonia.Layout.HorizontalAlignment TextAlignment =>
            IsRightAligned ? global::Avalonia.Layout.HorizontalAlignment.Right : global::Avalonia.Layout.HorizontalAlignment.Left;

        public IBrush Foreground => IsMuted ? UiColors.TextTertiaryBrush : RowTextBrush;

        public TextCellViewModel(UninstallerRow row, ColumnDefinition column, bool rightAligned = false) : base(row, column)
        {
            _isRightAligned = rightAligned;
            Refresh();
        }

        public string Text
        {
            get => _text;
            private set { _text = value; OnPropertyChanged(); OnPropertyChanged(nameof(Tooltip)); }
        }

        public string Tooltip => string.IsNullOrEmpty(_text) ? string.Empty : _text;

        public bool IsRightAligned
        {
            get => _isRightAligned;
            private set { _isRightAligned = value; OnPropertyChanged(); }
        }

        public bool IsMuted
        {
            get => _isMuted;
            private set { _isMuted = value; OnPropertyChanged(); OnPropertyChanged(nameof(Foreground)); }
        }

        public bool IsBold
        {
            get => _isBold;
            private set { _isBold = value; OnPropertyChanged(); }
        }

        public override void Refresh()
        {
            var entry = Row.Entry;
            var text = string.Empty;
            var muted = false;
            switch (Column.Id)
            {
                case ColumnId.Publisher:
                    text = entry.Publisher ?? string.Empty;
                    break;
                case ColumnId.DisplayVersion:
                    text = entry.DisplayVersion ?? string.Empty;
                    break;
                case ColumnId.InstallDate:
                    if (entry.InstallDate == default)
                    {
                        text = Localisable.Empty;
                        muted = true;
                    }
                    else
                    {
                        try
                        {
                            text = entry.InstallDate.ToShortDateString();
                        }
                        catch (SystemException)
                        {
                            text = Localisable.NotAvailable;
                        }
                    }
                    break;
                case ColumnId.Size:
                    text = entry.EstimatedSize.ToString();
                    break;
                case ColumnId.Startup:
                    text = entry.HasStartups.ToYesNo();
                    break;
                case ColumnId.Is64:
                    text = entry.Is64Bit.GetLocalisedName();
                    break;
                case ColumnId.UninstallString:
                    text = ColumnCatalog.GetUninstallString(entry);
                    break;
                case ColumnId.QuietUninstallString:
                    text = ColumnCatalog.GetQuietUninstallString(entry);
                    break;
                case ColumnId.InstallSource:
                    text = entry.InstallSource ?? string.Empty;
                    break;
                case ColumnId.InstallLocation:
                    text = entry.InstallLocation ?? string.Empty;
                    break;
                case ColumnId.UninstallerKind:
                    text = entry.UninstallerKind.GetLocalisedName();
                    break;
                case ColumnId.SystemComponent:
                    text = entry.SystemComponent.ToYesNo();
                    break;
                case ColumnId.Integrity:
                    text = ColumnCatalog.GetIntegrityText(entry);
                    break;
                case ColumnId.Certificate:
                    text = ColumnCatalog.GetCertificateText(entry);
                    break;
                case ColumnId.Protected:
                    text = entry.IsProtected.ToYesNo();
                    break;
                case ColumnId.RegistryKeyName:
                    text = entry.RegistryKeyName ?? string.Empty;
                    break;
                case ColumnId.Guid:
                    text = ColumnCatalog.FormatGuid(entry.BundleProviderKey);
                    break;
                case ColumnId.About:
                    text = entry.AboutUrl ?? string.Empty;
                    break;
                case ColumnId.CustomNote:
                    text = entry.CustomNote ?? string.Empty;
                    muted = string.IsNullOrEmpty(text);
                    break;
                default:
                    text = string.Empty;
                    break;
            }

            Text = text;
            IsMuted = muted || string.IsNullOrEmpty(text);
        }
    }

    public sealed class RatingCellViewModel : CellViewModel
    {
        private int _stars;
        private bool _hasRating;
        private string _displayText = string.Empty;
        private string _tooltip = string.Empty;

        public RatingCellViewModel(UninstallerRow row, ColumnDefinition column) : base(row, column)
        {
            Refresh();
        }

        /// <summary>Number of filled stars (0..4).</summary>
        public int Stars
        {
            get => _stars;
            private set
            {
                _stars = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(EmptyStars));
                OnPropertyChanged(nameof(FilledStarsText));
                OnPropertyChanged(nameof(EmptyStarsText));
            }
        }

        public int EmptyStars => HasRating ? 4 - _stars : 0;

        public string FilledStarsText => new string('★', Math.Max(0, Stars));
        public string EmptyStarsText => new string('★', Math.Max(0, EmptyStars));

        public bool HasRating
        {
            get => _hasRating;
            private set
            {
                _hasRating = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowPlaceholder));
                OnPropertyChanged(nameof(EmptyStars));
                OnPropertyChanged(nameof(FilledStarsText));
                OnPropertyChanged(nameof(EmptyStarsText));
            }
        }

        public bool ShowPlaceholder => !_hasRating;

        public string DisplayText
        {
            get => _displayText;
            private set { _displayText = value; OnPropertyChanged(); }
        }

        public string Tooltip
        {
            get => _tooltip;
            private set { _tooltip = value; OnPropertyChanged(); }
        }

        public override void Refresh()
        {
            var entry = Row.Entry;
            if (!Settings.Default.MiscUserRatings)
            {
                HasRating = false;
                Stars = 0;
                DisplayText = Localisable.NotAvailable;
                Tooltip = Localisable.NotAvailable;
                return;
            }

            if (string.IsNullOrEmpty(entry.RatingId))
            {
                HasRating = false;
                Stars = 0;
                DisplayText = Localisable.NotAvailable;
                Tooltip = Localisable.NotAvailable;
                return;
            }

            var rating = RatingService.Instance.GetRatingById(entry.RatingId);
            if (!rating.AverageRating.HasValue && !rating.MyRating.HasValue)
            {
                HasRating = false;
                Stars = 0;
                DisplayText = CommonStrings.Unknown;
                Tooltip = CommonStrings.Unknown;
                return;
            }

            // Same star thresholds as the original RatingRenderer
            var value = (float)(rating.MyRating ?? rating.AverageRating);
            int stars;
            if (value <= -8) stars = 1;
            else if (value <= 0) stars = 2;
            else if (value < 8) stars = 3;
            else stars = 4;

            HasRating = true;
            Stars = stars;
            DisplayText = string.Empty;
            Tooltip = rating.ToString();
        }
    }

    /// <summary>View model wrapping one application entry for display in the main list.</summary>
    public sealed class UninstallerRow : INotifyPropertyChanged
    {
        private bool _isChecked;
        private Bitmap? _icon;
        private IBrush _background = UiColors.TransparentBrush;
        private IReadOnlyList<CellViewModel> _cells = Array.Empty<CellViewModel>();

        public UninstallerRow(ApplicationUninstallerEntry entry)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            _icon = IconService.GetIcon(entry);
            _background = UiColors.GetRowBackground(entry);
        }

        public ApplicationUninstallerEntry Entry { get; }
        public string DisplayName => Entry.DisplayName ?? string.Empty;

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (_isChecked == value) return;
                _isChecked = value;
                OnPropertyChanged();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public Bitmap? Icon
        {
            get => _icon;
            private set { _icon = value; OnPropertyChanged(); }
        }

        public IBrush Background
        {
            get => _background;
            private set { _background = value; OnPropertyChanged(); }
        }

        public IReadOnlyList<CellViewModel> Cells
        {
            get => _cells;
            private set { _cells = value; OnPropertyChanged(); }
        }

        public NameCellViewModel? NameCell => _cells.OfType<NameCellViewModel>().FirstOrDefault();

        public event EventHandler? CheckedChanged;
        public event EventHandler? RatingClicked;
        public event PropertyChangedEventHandler? PropertyChanged;

        internal void RaiseRatingClicked() => RatingClicked?.Invoke(this, EventArgs.Empty);

        public void SetChecked(bool value, bool notifyCell = true)
        {
            if (_isChecked == value) return;
            _isChecked = value;
            OnPropertyChanged(nameof(IsChecked));
            if (notifyCell) NameCell?.NotifyCheckedChanged();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Recreates the cell list for the currently visible columns.</summary>
        public void RebuildCells(IEnumerable<ColumnDefinition> columns)
        {
            var cells = new List<CellViewModel>();
            foreach (var column in columns)
            {
                switch (column.Id)
                {
                    case ColumnId.DisplayName:
                        cells.Add(new NameCellViewModel(this, column));
                        break;
                    case ColumnId.Rating:
                        cells.Add(new RatingCellViewModel(this, column));
                        break;
                    case ColumnId.Size:
                        cells.Add(new TextCellViewModel(this, column, true));
                        break;
                    default:
                        cells.Add(new TextCellViewModel(this, column));
                        break;
                }
            }

            Cells = cells;
        }

        /// <summary>Re-reads all displayed values (after settings or post-processing changed the entry).</summary>
        public void RefreshVisuals()
        {
            Icon = IconService.GetIcon(Entry);
            Background = UiColors.GetRowBackground(Entry);
            foreach (var cell in _cells)
                cell.Refresh();
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
