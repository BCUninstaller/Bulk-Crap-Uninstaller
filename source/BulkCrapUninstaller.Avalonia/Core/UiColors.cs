using System;
using Avalonia.Media;
using BulkCrapUninstaller.Properties;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>
    ///     Dark-theme palette and application row coloring. The color meanings are identical to the original
    ///     ApplicationListColors, adjusted so they stay readable on a dark background.
    /// </summary>
    public static class UiColors
    {
        public static readonly Color Accent = Color.Parse("#4CC2FF");
        public static readonly Color AccentMuted = Color.Parse("#2B6E8F");
        public static readonly Color TextPrimary = Color.Parse("#F3F3F3");
        public static readonly Color TextSecondary = Color.Parse("#B4B4BE");
        public static readonly Color TextTertiary = Color.Parse("#8C8C96");
        public static readonly Color Success = Color.Parse("#6CCB5F");
        public static readonly Color Warning = Color.Parse("#FFC83D");
        public static readonly Color Danger = Color.Parse("#FF6B6B");

        public static readonly IBrush TextPrimaryBrush = new SolidColorBrush(TextPrimary);
        public static readonly IBrush TextSecondaryBrush = new SolidColorBrush(TextSecondary);
        public static readonly IBrush TextTertiaryBrush = new SolidColorBrush(TextTertiary);
        public static readonly IBrush AccentBrush = new SolidColorBrush(Accent);
        public static readonly IBrush SuccessBrush = new SolidColorBrush(Success);
        public static readonly IBrush WarningBrush = new SolidColorBrush(Warning);
        public static readonly IBrush DangerBrush = new SolidColorBrush(Danger);
        public static readonly IBrush TransparentBrush = Brushes.Transparent;

        public static readonly IBrush VerifiedBrush = new SolidColorBrush(Color.FromArgb(0x3A, 70, 160, 95));
        public static readonly IBrush UnverifiedBrush = new SolidColorBrush(Color.FromArgb(0x3A, 70, 130, 200));
        public static readonly IBrush InvalidBrush = new SolidColorBrush(Color.FromArgb(0x30, 150, 150, 165));
        public static readonly IBrush UnregisteredBrush = new SolidColorBrush(Color.FromArgb(0x3C, 235, 110, 90));
        public static readonly IBrush WindowsFeatureBrush = new SolidColorBrush(Color.FromArgb(0x3C, 170, 120, 235));
        public static readonly IBrush WindowsStoreAppBrush = new SolidColorBrush(Color.FromArgb(0x36, 70, 200, 220));

        // Color-blind palette (same hues as the original ApplicationListColors.ColorBlind)
        public static readonly IBrush CbVerifiedBrush = new SolidColorBrush(Color.FromArgb(0x55, 246, 56, 45));
        public static readonly IBrush CbUnverifiedBrush = new SolidColorBrush(Color.FromArgb(0x55, 252, 141, 89));
        public static readonly IBrush CbInvalidBrush = new SolidColorBrush(Color.FromArgb(0x55, 81, 137, 211));
        public static readonly IBrush CbUnregisteredBrush = new SolidColorBrush(Color.FromArgb(0x55, 145, 191, 219));
        public static readonly IBrush CbWindowsFeatureBrush = new SolidColorBrush(Color.FromArgb(0x55, 254, 224, 144));
        public static readonly IBrush CbWindowsStoreAppBrush = new SolidColorBrush(Color.FromArgb(0x55, 201, 218, 222));
        public static readonly IBrush CbDefaultTreemapBrush = new SolidColorBrush(Color.FromArgb(0xC0, 96, 125, 139));

        // Treemap tile colors (more opaque so labels remain readable)
        public static readonly IBrush TreeVerifiedBrush = new SolidColorBrush(Color.Parse("#2F6B47"));
        public static readonly IBrush TreeUnverifiedBrush = new SolidColorBrush(Color.Parse("#335C8F"));
        public static readonly IBrush TreeInvalidBrush = new SolidColorBrush(Color.Parse("#4A4A54"));
        public static readonly IBrush TreeUnregisteredBrush = new SolidColorBrush(Color.Parse("#8A3B2F"));
        public static readonly IBrush TreeWindowsFeatureBrush = new SolidColorBrush(Color.Parse("#5D3F92"));
        public static readonly IBrush TreeWindowsStoreAppBrush = new SolidColorBrush(Color.Parse("#24697A"));
        public static readonly IBrush TreeDefaultBrush = new SolidColorBrush(Color.Parse("#3E4756"));

        // Opaque color-blind colors for the legend chips
        private static readonly IBrush CbOpaqueVerifiedBrush = new SolidColorBrush(Color.Parse("#D9483B"));
        private static readonly IBrush CbOpaqueUnverifiedBrush = new SolidColorBrush(Color.Parse("#E07A45"));
        private static readonly IBrush CbOpaqueInvalidBrush = new SolidColorBrush(Color.Parse("#4E86C7"));
        private static readonly IBrush CbOpaqueUnregisteredBrush = new SolidColorBrush(Color.Parse("#7FA9C9"));
        private static readonly IBrush CbOpaqueWindowsFeatureBrush = new SolidColorBrush(Color.Parse("#D9BE6E"));
        private static readonly IBrush CbOpaqueWindowsStoreAppBrush = new SolidColorBrush(Color.Parse("#A9BEC8"));

        public static IBrush LegendVerified => Colorblind ? CbOpaqueVerifiedBrush : TreeVerifiedBrush;
        public static IBrush LegendUnverified => Colorblind ? CbOpaqueUnverifiedBrush : TreeUnverifiedBrush;
        public static IBrush LegendInvalid => Colorblind ? CbOpaqueInvalidBrush : TreeInvalidBrush;
        public static IBrush LegendOrphaned => Colorblind ? CbOpaqueUnregisteredBrush : TreeUnregisteredBrush;
        public static IBrush LegendWinFeature => Colorblind ? CbOpaqueWindowsFeatureBrush : TreeWindowsFeatureBrush;
        public static IBrush LegendStoreApp => Colorblind ? CbOpaqueWindowsStoreAppBrush : TreeWindowsStoreAppBrush;

        public static bool Colorblind => Settings.Default.MiscColorblind;

        /// <summary>Background tint of a list row (empty brush means no special color).</summary>
        public static IBrush GetRowBackground(ApplicationUninstallerEntry entry)
        {
            var cb = Colorblind;
            if (Settings.Default.AdvancedHighlightSpecial)
            {
                if (entry.UninstallerKind == UninstallerType.WindowsFeature)
                    return cb ? CbWindowsFeatureBrush : WindowsFeatureBrush;
                if (entry.UninstallerKind == UninstallerType.StoreApp)
                    return cb ? CbWindowsStoreAppBrush : WindowsStoreAppBrush;
                if (entry.IsOrphaned)
                    return cb ? CbUnregisteredBrush : UnregisteredBrush;
            }

            if (!entry.IsValid && Settings.Default.AdvancedTestInvalid)
                return cb ? CbInvalidBrush : InvalidBrush;

            if (Settings.Default.AdvancedTestCertificates)
            {
                var result = entry.IsCertificateValid(true);
                if (result.HasValue)
                    return result.Value
                        ? (cb ? CbVerifiedBrush : VerifiedBrush)
                        : (cb ? CbUnverifiedBrush : UnverifiedBrush);
            }

            return TransparentBrush;
        }

        /// <summary>Opaque color used for treemap tiles.</summary>
        public static IBrush GetTreemapBrush(ApplicationUninstallerEntry entry)
        {
            var cb = Colorblind;
            if (entry.UninstallerKind == UninstallerType.WindowsFeature)
                return cb ? CbWindowsFeatureBrush : TreeWindowsFeatureBrush;
            if (entry.UninstallerKind == UninstallerType.StoreApp)
                return cb ? CbWindowsStoreAppBrush : TreeWindowsStoreAppBrush;
            if (entry.IsOrphaned)
                return cb ? CbUnregisteredBrush : TreeUnregisteredBrush;
            if (!entry.IsValid)
                return cb ? CbInvalidBrush : TreeInvalidBrush;
            if (Settings.Default.AdvancedTestCertificates)
            {
                var result = entry.IsCertificateValid(true);
                if (result.HasValue)
                    return result.Value
                        ? (cb ? CbVerifiedBrush : TreeVerifiedBrush)
                        : (cb ? CbUnverifiedBrush : TreeUnverifiedBrush);
            }

            return cb ? CbDefaultTreemapBrush : TreeDefaultBrush;
        }
    }
}
