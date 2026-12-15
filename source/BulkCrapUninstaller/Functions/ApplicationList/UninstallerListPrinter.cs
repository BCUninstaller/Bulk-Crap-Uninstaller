/*
    Copyright (c) 2026 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BrightIdeasSoftware;
using BulkCrapUninstaller.Properties;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList
{
    /// <summary>
    /// Prints the currently displayed (filtered, sorted and grouped) application list
    /// using the currently visible columns.
    /// </summary>
    internal sealed class UninstallerListPrinter : IDisposable
    {
        private const int HorizontalPadding = 4;
        private const int VerticalPadding = 3;
        private const int MinimumColumnWidth = 24;

        private readonly Font _bodyFont;
        private readonly Font _headerFont;
        private readonly Font _titleFont;
        private readonly Pen _borderPen;
        private readonly SolidBrush _headerBrush;
        private readonly SolidBrush _groupBrush;
        private readonly StringFormat _cellFormat;
        private readonly StringFormat _rightFormat;
        private readonly PrintDocument _document;
        private readonly IReadOnlyList<OLVColumn> _columns;
        private readonly List<PrintRow> _rows;
        private readonly int[] _preferredColumnWidths;

        private int[] _columnWidths;
        private int _rowIndex;
        private int _pageNumber;

        public UninstallerListPrinter(ObjectListView listView)
        {
            if (listView == null) throw new ArgumentNullException(nameof(listView));

            _columns = listView.ColumnsInDisplayOrder
                .Where(column => column != null && column.IsVisible && column.Width > 0)
                .ToList();
            _preferredColumnWidths = _columns.Select(column => Math.Max(1, column.Width)).ToArray();
            _rows = BuildRows(listView, _columns);

            var baseFont = SystemFonts.DefaultFont;
            _bodyFont = new Font(baseFont, FontStyle.Regular);
            _headerFont = new Font(baseFont, FontStyle.Bold);
            _titleFont = new Font(baseFont.FontFamily, baseFont.SizeInPoints + 4f, FontStyle.Bold);

            _borderPen = new Pen(Color.Gray, 0.5f);
            _headerBrush = new SolidBrush(Color.FromArgb(235, 235, 235));
            _groupBrush = new SolidBrush(Color.FromArgb(245, 245, 245));

            _cellFormat = (StringFormat)StringFormat.GenericDefault.Clone();
            _cellFormat.FormatFlags |= StringFormatFlags.NoWrap;
            _cellFormat.LineAlignment = StringAlignment.Center;
            _cellFormat.Trimming = StringTrimming.EllipsisCharacter;

            _rightFormat = (StringFormat)StringFormat.GenericDefault.Clone();
            _rightFormat.Alignment = StringAlignment.Far;
            _rightFormat.FormatFlags |= StringFormatFlags.NoWrap;
            _rightFormat.LineAlignment = StringAlignment.Center;

            _document = new PrintDocument
            {
                DocumentName = Localisable.PrintList_Title
            };
            _document.DefaultPageSettings.Margins = new Margins(50, 50, 50, 50);
            _document.DefaultPageSettings.Landscape = _columns.Count > 4;
            _document.BeginPrint += OnBeginPrint;
            _document.PrintPage += OnPrintPage;
        }

        public PrintDocument Document => _document;

        public void Print()
        {
            _document.Print();
        }

        public void Dispose()
        {
            _document.Dispose();
            _bodyFont.Dispose();
            _headerFont.Dispose();
            _titleFont.Dispose();
            _borderPen.Dispose();
            _headerBrush.Dispose();
            _groupBrush.Dispose();
            _cellFormat.Dispose();
            _rightFormat.Dispose();
        }

        /// <summary>
        /// Scale preferred column widths to fit the available width, keeping every column at least
        /// minimumWidth wide (unless the page is too narrow even for that). The returned widths always
        /// add up to availableWidth.
        /// </summary>
        internal static int[] DistributeColumnWidths(IReadOnlyList<int> preferredWidths, int availableWidth, int minimumWidth)
        {
            if (preferredWidths == null) throw new ArgumentNullException(nameof(preferredWidths));

            var count = preferredWidths.Count;
            if (count == 0) return Array.Empty<int>();

            var widths = new int[count];
            if (availableWidth <= 0) return widths;

            var effectiveMinimum = Math.Max(1, Math.Min(Math.Max(1, minimumWidth), availableWidth / count));
            if (effectiveMinimum * count >= availableWidth)
            {
                for (var i = 0; i < count; i++)
                    widths[i] = availableWidth / count;
                for (var i = 0; i < availableWidth % count; i++)
                    widths[i]++;
                return widths;
            }

            var weights = preferredWidths.Select(width => Math.Max(1, width)).ToArray();
            var totalWeight = weights.Sum();
            var fractions = new double[count];
            var assigned = 0;

            for (var i = 0; i < count; i++)
            {
                var exact = availableWidth * (double)weights[i] / totalWeight;
                var width = Math.Max(effectiveMinimum, (int)Math.Floor(exact));
                widths[i] = width;
                assigned += width;
                fractions[i] = exact - Math.Floor(exact);
            }

            var difference = availableWidth - assigned;
            if (difference > 0)
            {
                var order = Enumerable.Range(0, count)
                    .OrderByDescending(index => fractions[index])
                    .ThenByDescending(index => weights[index])
                    .ToArray();
                for (var i = 0; i < difference; i++)
                    widths[order[i % count]]++;
            }
            else
            {
                while (difference < 0)
                {
                    var candidate = -1;
                    for (var i = 0; i < count; i++)
                    {
                        if (widths[i] <= effectiveMinimum) continue;
                        if (candidate < 0 || widths[i] > widths[candidate])
                            candidate = i;
                    }
                    if (candidate < 0) break;
                    widths[candidate]--;
                    difference++;
                }
            }

            return widths;
        }

        private static List<PrintRow> BuildRows(ObjectListView listView, IReadOnlyList<OLVColumn> columns)
        {
            var rows = new List<PrintRow>();
            var addedGroupedRows = false;

            if (listView.ShowGroups && listView.Groups.Count > 0)
            {
                foreach (ListViewGroup group in listView.Groups)
                {
                    var groupRows = new List<PrintRow>();
                    foreach (ListViewItem item in group.Items)
                    {
                        if (item is OLVListItem olvItem && olvItem.RowObject is ApplicationUninstallerEntry entry)
                            groupRows.Add(PrintRow.CreateEntry(entry, columns));
                    }

                    if (groupRows.Count == 0) continue;

                    if (!string.IsNullOrEmpty(group.Header))
                        rows.Add(PrintRow.CreateGroup(group.Header));
                    rows.AddRange(groupRows);
                    addedGroupedRows = true;
                }
            }

            if (!addedGroupedRows)
            {
                rows.Clear();
                foreach (ListViewItem item in listView.Items)
                {
                    if (item is OLVListItem olvItem && olvItem.RowObject is ApplicationUninstallerEntry entry)
                        rows.Add(PrintRow.CreateEntry(entry, columns));
                }
            }

            return rows;
        }

        private void OnBeginPrint(object sender, PrintEventArgs e)
        {
            _rowIndex = 0;
            _pageNumber = 1;
            _columnWidths = null;
        }

        private void OnPrintPage(object sender, PrintPageEventArgs e)
        {
            var graphics = e.Graphics;
            var bounds = e.MarginBounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                e.HasMorePages = false;
                return;
            }

            var titleHeight = MeasureRowHeight(graphics, _titleFont, VerticalPadding * 2);
            var headerHeight = MeasureRowHeight(graphics, _headerFont, VerticalPadding * 2);
            var bodyHeight = MeasureRowHeight(graphics, _bodyFont, VerticalPadding * 2);
            var footerHeight = MeasureRowHeight(graphics, _bodyFont, VerticalPadding * 2);

            _columnWidths ??= DistributeColumnWidths(_preferredColumnWidths, bounds.Width, MinimumColumnWidth);

            var y = bounds.Top;

            graphics.DrawString(Localisable.PrintList_Title, _titleFont, Brushes.Black,
                new RectangleF(bounds.Left, y, bounds.Width, titleHeight), _cellFormat);
            var generatedText = string.Format(CultureInfo.CurrentCulture, Localisable.PrintList_Generated,
                DateTime.Now.ToString("g", CultureInfo.CurrentCulture));
            graphics.DrawString(generatedText, _bodyFont, Brushes.Black,
                new RectangleF(bounds.Left, y, bounds.Width, titleHeight), _rightFormat);
            y += titleHeight + 4;

            y = DrawColumnHeader(graphics, bounds, y, headerHeight);

            var footerText = string.Format(CultureInfo.CurrentCulture, Localisable.PrintList_PageNumber, _pageNumber);
            graphics.DrawString(footerText, _bodyFont, Brushes.Black,
                new RectangleF(bounds.Left, bounds.Bottom - footerHeight, bounds.Width, footerHeight), _rightFormat);

            var contentBottom = bounds.Bottom - footerHeight - 4;

            while (_rowIndex < _rows.Count)
            {
                var row = _rows[_rowIndex];
                var rowHeight = bodyHeight;

                if (y + rowHeight > contentBottom)
                {
                    _pageNumber++;
                    e.HasMorePages = true;
                    return;
                }

                // Avoid leaving a group header alone at the bottom of a page
                if (row.IsGroup && _rowIndex + 1 < _rows.Count && !_rows[_rowIndex + 1].IsGroup &&
                    y + rowHeight + bodyHeight > contentBottom)
                {
                    _pageNumber++;
                    e.HasMorePages = true;
                    return;
                }

                if (row.IsGroup)
                    DrawGroupRow(graphics, bounds, y, row.GroupTitle, rowHeight);
                else
                    DrawDataRow(graphics, bounds, y, row.Cells, bodyHeight);

                y += rowHeight;
                _rowIndex++;
            }

            e.HasMorePages = false;
        }

        private int DrawColumnHeader(Graphics graphics, Rectangle bounds, int y, int height)
        {
            var headerRect = new Rectangle(bounds.Left, y, bounds.Width, height);
            graphics.FillRectangle(_headerBrush, headerRect);

            var x = bounds.Left;
            for (var i = 0; i < _columns.Count; i++)
            {
                var cellRect = new RectangleF(x + HorizontalPadding, y,
                    Math.Max(0, _columnWidths[i] - HorizontalPadding * 2), height);
                if (cellRect.Width > 0)
                    graphics.DrawString(_columns[i].Text, _headerFont, Brushes.Black, cellRect, _cellFormat);

                x += _columnWidths[i];
                graphics.DrawLine(_borderPen, x, y, x, y + height);
            }

            graphics.DrawLine(_borderPen, bounds.Left, y + height, bounds.Right, y + height);
            return y + height;
        }

        private void DrawGroupRow(Graphics graphics, Rectangle bounds, int y, string title, int height)
        {
            graphics.FillRectangle(_groupBrush, new Rectangle(bounds.Left, y, bounds.Width, height));
            graphics.DrawString(title, _headerFont, Brushes.Black,
                new RectangleF(bounds.Left + HorizontalPadding, y,
                    Math.Max(0, bounds.Width - HorizontalPadding * 2), height), _cellFormat);
            graphics.DrawLine(_borderPen, bounds.Left, y + height, bounds.Right, y + height);
        }

        private void DrawDataRow(Graphics graphics, Rectangle bounds, int y, string[] cells, int height)
        {
            var x = bounds.Left;
            for (var i = 0; i < cells.Length && i < _columnWidths.Length; i++)
            {
                var cellRect = new RectangleF(x + HorizontalPadding, y,
                    Math.Max(0, _columnWidths[i] - HorizontalPadding * 2), height);
                if (cellRect.Width > 0 && !string.IsNullOrEmpty(cells[i]))
                    graphics.DrawString(cells[i], _bodyFont, Brushes.Black, cellRect, _cellFormat);

                x += _columnWidths[i];
                graphics.DrawLine(_borderPen, x, y, x, y + height);
            }

            graphics.DrawLine(_borderPen, bounds.Left, y + height, bounds.Right, y + height);
        }

        private static int MeasureRowHeight(Graphics graphics, Font font, int padding)
        {
            return (int)Math.Ceiling(font.GetHeight(graphics)) + padding;
        }

        private static string NormalizeCellText(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }

        private sealed class PrintRow
        {
            private PrintRow(string groupTitle, string[] cells)
            {
                GroupTitle = groupTitle;
                Cells = cells;
            }

            public string GroupTitle { get; }
            public string[] Cells { get; }
            public bool IsGroup => Cells == null;

            public static PrintRow CreateGroup(string title) => new(title, null);

            public static PrintRow CreateEntry(ApplicationUninstallerEntry entry, IReadOnlyList<OLVColumn> columns)
            {
                var cells = new string[columns.Count];
                for (var i = 0; i < columns.Count; i++)
                {
                    string value;
                    try
                    {
                        value = columns[i].GetStringValue(entry);
                    }
                    catch (Exception)
                    {
                        value = string.Empty;
                    }
                    cells[i] = NormalizeCellText(value);
                }
                return new PrintRow(null, cells);
            }
        }
    }
}
