using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BulkCrapUninstaller.Avalonia.Core;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Controls
{
    public sealed class TreeMapSliceEventArgs : EventArgs
    {
        public TreeMapSliceEventArgs(IReadOnlyList<ApplicationUninstallerEntry> objects, Rect rect, bool addToSelection, bool rightClick)
        {
            Objects = objects;
            Rect = rect;
            AddToSelection = addToSelection;
            IsRightClick = rightClick;
        }

        public IReadOnlyList<ApplicationUninstallerEntry> Objects { get; }
        public Rect Rect { get; }
        public bool AddToSelection { get; }
        public bool IsRightClick { get; }
    }

    /// <summary>
    ///     Squarified storage treemap. Replaces SimpleTreeMap.TreeMap (WinForms); same data inputs (estimated size in
    ///     KB and the application color), with hover/selection/click/right-click support.
    /// </summary>
    public sealed class TreeMapControl : Control
    {
        private sealed class Slice
        {
            public ApplicationUninstallerEntry Entry = null!;
            public Rect Rect;
        }

        private static readonly IBrush TileBorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0));
        private static readonly IBrush SelectedBorderBrush = new SolidColorBrush(Color.Parse("#FFFFFF"));
        private static readonly IBrush HoverBorderBrush = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));
        private static readonly Typeface LabelTypeface = new("Segoe UI", FontStyle.Normal, FontWeight.SemiBold);

        private readonly List<Slice> _slices = new();
        private List<ApplicationUninstallerEntry> _items = new();
        private HashSet<ApplicationUninstallerEntry> _selected = new();
        private Slice? _hovered;

        public TreeMapControl()
        {
            ClipToBounds = true;
            Focusable = false;
        }

        public event EventHandler<TreeMapSliceEventArgs>? SliceClicked;
        public event EventHandler<TreeMapSliceEventArgs>? SliceRightClicked;
        public event EventHandler<TreeMapSliceEventArgs>? SliceHovered;
        public event EventHandler? SliceLeave;

        public bool HasData => _items.Count > 0;

        public void Populate(IEnumerable<ApplicationUninstallerEntry> entries)
        {
            _items = entries.Where(x => x.EstimatedSize.GetKbSize() > 0).ToList();
            _hovered = null;
            InvalidateVisual();
        }

        public void SetSelectedObjects(IEnumerable<ApplicationUninstallerEntry> selected)
        {
            _selected = new HashSet<ApplicationUninstallerEntry>(selected);
            InvalidateVisual();
        }

        public IReadOnlyList<ApplicationUninstallerEntry> GetSliceUnder(Point p)
        {
            for (var i = _slices.Count - 1; i >= 0; i--)
            {
                if (_slices[i].Rect.Contains(p))
                    return new[] { _slices[i].Entry };
            }

            return Array.Empty<ApplicationUninstallerEntry>();
        }

        private void RebuildLayout(Size size)
        {
            _slices.Clear();
            if (size.Width < 4 || size.Height < 4 || _items.Count == 0) return;

            var rect = new Rect(0, 0, size.Width, size.Height);
            var entries = _items.Select(x => new { Entry = x, Value = (double)Math.Max(1, x.EstimatedSize.GetKbSize()) })
                .OrderByDescending(x => x.Value).ToList();
            var total = entries.Sum(x => x.Value);
            if (total <= 0 || double.IsNaN(total) || double.IsInfinity(total)) return;

            var areaFactor = rect.Width * rect.Height / total;
            var values = entries.Select(x => new ValueItem { Entry = x.Entry, Area = x.Value * areaFactor }).ToList();

            var index = 0;
            while (index < values.Count)
            {
                var count = NextRowIndex(values, index, rect);
                rect = LayoutRow(values, index, count, rect);
                index = count;
            }
        }

        private sealed class ValueItem
        {
            public ApplicationUninstallerEntry Entry = null!;
            public double Area;
        }

        private static double WorstRatio(double rowArea, double rowMin, double rowMax, double shortSide)
        {
            if (rowArea <= 0 || rowMin <= 0 || shortSide <= 0) return double.MaxValue;
            var side2 = shortSide * shortSide;
            var area2 = rowArea * rowArea;
            return Math.Max(side2 * rowMax / area2, area2 / (side2 * rowMin));
        }

        private static int NextRowIndex(IReadOnlyList<ValueItem> items, int start, Rect rect)
        {
            var shortSide = Math.Min(rect.Width, rect.Height);
            var rowArea = items[start].Area;
            var rowMin = items[start].Area;
            var rowMax = items[start].Area;
            var end = start + 1;
            while (end < items.Count)
            {
                var area = items[end].Area;
                var newArea = rowArea + area;
                var newMin = Math.Min(rowMin, area);
                var newMax = Math.Max(rowMax, area);
                if (WorstRatio(rowArea, rowMin, rowMax, shortSide) < WorstRatio(newArea, newMin, newMax, shortSide))
                    break;
                rowArea = newArea;
                rowMin = newMin;
                rowMax = newMax;
                end++;
            }

            return end;
        }

        private Rect LayoutRow(IReadOnlyList<ValueItem> items, int start, int end, Rect rect)
        {
            var rowArea = 0.0;
            for (var i = start; i < end; i++) rowArea += items[i].Area;
            if (rowArea <= 0) return rect;

            var widthFirst = rect.Width >= rect.Height;
            var shortSide = widthFirst ? rect.Height : rect.Width;
            if (shortSide <= 0.0001) return rect;
            var thickness = rowArea / shortSide;

            if (widthFirst)
            {
                // vertical strip on the left
                var x = rect.X;
                var y = rect.Y;
                var stripWidth = Math.Min(thickness, rect.Width);
                for (var i = start; i < end; i++)
                {
                    var h = stripWidth <= 0 ? 0 : items[i].Area / stripWidth;
                    h = Math.Min(h, rect.Bottom - y);
                    _slices.Add(new Slice { Entry = items[i].Entry, Rect = new Rect(x, y, stripWidth, Math.Max(0, h)) });
                    y += h;
                }

                return new Rect(rect.X + stripWidth, rect.Y, Math.Max(0, rect.Width - stripWidth), rect.Height);
            }
            else
            {
                // horizontal strip on the top
                var x = rect.X;
                var y = rect.Y;
                var stripHeight = Math.Min(thickness, rect.Height);
                for (var i = start; i < end; i++)
                {
                    var w = stripHeight <= 0 ? 0 : items[i].Area / stripHeight;
                    w = Math.Min(w, rect.Right - x);
                    _slices.Add(new Slice { Entry = items[i].Entry, Rect = new Rect(x, y, Math.Max(0, w), stripHeight) });
                    x += w;
                }

                return new Rect(rect.X, rect.Y + stripHeight, rect.Width, Math.Max(0, rect.Height - stripHeight));
            }
        }

        public override void Render(DrawingContext context)
        {
            var size = Bounds.Size;
            RebuildLayout(size);

            if (_slices.Count == 0)
            {
                var hint = new FormattedText("No size data to display", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 12, UiColors.TextTertiaryBrush);
                context.DrawText(hint, new Point(Math.Max(0, (size.Width - hint.Width) / 2), Math.Max(0, (size.Height - hint.Height) / 2)));
                return;
            }

            foreach (var slice in _slices)
            {
                var rect = slice.Rect;
                if (rect.Width < 0.5 || rect.Height < 0.5) continue;
                var rounded = new RoundedRect(rect.Deflate(0.5), 3);
                context.DrawRectangle(UiColors.GetTreemapBrush(slice.Entry), null, rounded);
                var border = ReferenceEquals(slice, _hovered)
                    ? HoverBorderBrush
                    : _selected.Contains(slice.Entry)
                        ? SelectedBorderBrush
                        : TileBorderBrush;
                context.DrawRectangle(null, new Pen(border, ReferenceEquals(slice, _hovered) || _selected.Contains(slice.Entry) ? 1.5 : 1), rounded);

                if (rect.Width >= 44 && rect.Height >= 20)
                {
                    var text = new FormattedText(slice.Entry.DisplayName ?? string.Empty, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                        LabelTypeface, 11, Brushes.White)
                    {
                        MaxTextWidth = Math.Max(1, rect.Width - 8),
                        MaxTextHeight = Math.Max(1, rect.Height - 4),
                        Trimming = TextTrimming.CharacterEllipsis
                    };
                    using (context.PushClip(rect))
                    {
                        context.DrawText(text, new Point(rect.X + 4, rect.Y + 2));
                    }
                }
            }
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var result = base.ArrangeOverride(finalSize);
            InvalidateVisual();
            return result;
        }

        private void UpdateHover(Point position)
        {
            Slice? found = null;
            for (var i = _slices.Count - 1; i >= 0; i--)
            {
                if (_slices[i].Rect.Contains(position))
                {
                    found = _slices[i];
                    break;
                }
            }

            if (ReferenceEquals(found, _hovered)) return;
            _hovered = found;
            Cursor = found != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
            InvalidateVisual();
            if (found != null)
                SliceHovered?.Invoke(this, new TreeMapSliceEventArgs(new[] { found.Entry }, found.Rect, false, false));
            else
                SliceLeave?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            UpdateHover(e.GetPosition(this));
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            if (_hovered != null)
            {
                _hovered = null;
                Cursor = Cursor.Default;
                InvalidateVisual();
                SliceLeave?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var point = e.GetPosition(this);
            UpdateHover(point);
            if (_hovered == null) return;

            var properties = e.GetCurrentPoint(this).Properties;
            var add = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            var args = new TreeMapSliceEventArgs(new[] { _hovered.Entry }, _hovered.Rect, add, properties.IsRightButtonPressed);
            if (properties.IsRightButtonPressed)
            {
                SliceRightClicked?.Invoke(this, args);
                e.Handled = true;
            }
            else if (properties.IsLeftButtonPressed)
            {
                SliceClicked?.Invoke(this, args);
                e.Handled = true;
            }
        }
    }
}
