using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Avalonia.Core;

namespace BulkCrapUninstaller.Avalonia.Controls
{
    /// <summary>
    ///     Color legend card used inside the sidebar and, when the sidebar is hidden, as a compact overlay over the
    ///     application list. Colors follow the normal / color-blind palette of the row highlighting.
    /// </summary>
    public partial class ColorLegendControl : UserControl
    {
        public ColorLegendControl()
        {
            InitializeComponent();
        }

        /// <summary>Raised when the user clicks the close (✕) button of the legend.</summary>
        public event EventHandler? CloseRequested;

        /// <summary>Shows the "drag to move" hint (used for the floating, draggable legend overlay).</summary>
        public bool ShowDragHint
        {
            get => DragHint.IsVisible;
            set => DragHint.IsVisible = value;
        }

        /// <summary>
        ///     Updates which legend entries are shown and refreshes chip colors. Returns true when at least one entry is
        ///     visible.
        /// </summary>
        public bool UpdateLegend(bool certificates, bool invalid, bool storeApp, bool orphaned, bool winFeature)
        {
            VerifiedRow.IsVisible = certificates;
            UnverifiedRow.IsVisible = certificates;
            InvalidRow.IsVisible = invalid;
            StoreAppRow.IsVisible = storeApp;
            OrphanedRow.IsVisible = orphaned;
            WinFeatureRow.IsVisible = winFeature;

            VerifiedChip.Background = UiColors.LegendVerified;
            UnverifiedChip.Background = UiColors.LegendUnverified;
            InvalidChip.Background = UiColors.LegendInvalid;
            OrphanedChip.Background = UiColors.LegendOrphaned;
            WinFeatureChip.Background = UiColors.LegendWinFeature;
            StoreAppChip.Background = UiColors.LegendStoreApp;

            return certificates || invalid || storeApp || orphaned || winFeature;
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
