using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BulkCrapUninstaller.Properties;
using Klocman.Extensions;
using Klocman.IO;
using Klocman.Localising;
using Klocman.Resources;
using Klocman.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Models
{
    /// <summary>
    ///     Column definitions and value formatting ported from UninstallerListConfigurator / ListViewDelegates /
    ///     ApplicationListConstants of the original frontend.
    /// </summary>
    public static class ColumnCatalog
    {
        private static readonly string UninstallStringTrimString = "\"" + Program.AssemblyLocation.FullName + "\\";

        public static List<ColumnDefinition> CreateDefaults()
        {
            var columns = new List<ColumnDefinition>
            {
                new(ColumnId.DisplayName, "Name", 300)
                {
                    IsHideable = false,
                    GroupKey = GetFirstCharGroupKey,
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.DisplayName ?? string.Empty, b.DisplayName ?? string.Empty)
                },
                new(ColumnId.Rating, "User rating", 92)
                {
                    GroupKey = GetRatingGroupKey,
                    Compare = CompareRating
                },
                new(ColumnId.Publisher, "Publisher", 160)
                {
                    GroupKey = e => string.IsNullOrEmpty(e.PublisherTrimmed) ? CommonStrings.Unknown : e.PublisherTrimmed,
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Publisher ?? string.Empty, b.Publisher ?? string.Empty)
                },
                new(ColumnId.DisplayVersion, "Version", 90)
                {
                    GroupKey = GetVersionGroupKey,
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.DisplayVersion ?? string.Empty, b.DisplayVersion ?? string.Empty)
                },
                new(ColumnId.InstallDate, "Install Date", 92)
                {
                    GroupKey = e => e.InstallDate == default ? Localisable.Empty : e.InstallDate.Year.ToString(),
                    Compare = (a, b) => a.InstallDate.CompareTo(b.InstallDate)
                },
                new(ColumnId.Size, "Size", 84)
                {
                    GroupKey = e => e.EstimatedSize.GetRoundedKbSize().ToString(),
                    GroupTitle = key => long.TryParse(key, out var kb) ? FileSize.GetUnitName(kb) : key,
                    Compare = (a, b) => a.EstimatedSize.GetKbSize().CompareTo(b.EstimatedSize.GetKbSize())
                },
                new(ColumnId.Startup, "Startup", 62)
                {
                    GroupKey = e => e.HasStartups.ToYesNo(),
                    Compare = (a, b) => a.HasStartups.CompareTo(b.HasStartups)
                },
                new(ColumnId.Is64, "64bit", 62)
                {
                    GroupKey = e => e.Is64Bit.GetLocalisedName(),
                    Compare = (a, b) => a.Is64Bit.CompareTo(b.Is64Bit)
                },
                new(ColumnId.UninstallString, "Uninstall command", 180)
                {
                    GroupKey = e => GetFuzzyDirectory(e.UninstallString),
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.UninstallString ?? string.Empty, b.UninstallString ?? string.Empty)
                },
                new(ColumnId.QuietUninstallString, "Quiet uninstall command", 180)
                {
                    GroupKey = e => GetFuzzyDirectory(e.QuietUninstallString),
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.QuietUninstallString ?? string.Empty, b.QuietUninstallString ?? string.Empty)
                },
                new(ColumnId.InstallSource, "Install Source", 160)
                {
                    GroupKey = e => GetFuzzyDirectory(e.InstallSource),
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.InstallSource ?? string.Empty, b.InstallSource ?? string.Empty)
                },
                new(ColumnId.InstallLocation, "Install Location", 170)
                {
                    GroupKey = e => GetFuzzyDirectory(e.InstallLocation),
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.InstallLocation ?? string.Empty, b.InstallLocation ?? string.Empty)
                },
                new(ColumnId.UninstallerKind, "Uninstaller Kind", 120)
                {
                    GroupKey = e => e.UninstallerKind.GetLocalisedName(),
                    Compare = (a, b) => a.UninstallerKind.CompareTo(b.UninstallerKind)
                },
                new(ColumnId.SystemComponent, "System Component", 80)
                {
                    GroupKey = e => e.SystemComponent.ToYesNo(),
                    Compare = (a, b) => a.SystemComponent.CompareTo(b.SystemComponent)
                },
                new(ColumnId.Integrity, "Integrity", 100)
                {
                    GroupKey = e => GetIntegrityText(e),
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(GetIntegrityText(a), GetIntegrityText(b))
                },
                new(ColumnId.Certificate, "Certificate", 92)
                {
                    GroupKey = e => GetCertificateText(e),
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(GetCertificateText(a), GetCertificateText(b))
                },
                new(ColumnId.Protected, "Protected", 70)
                {
                    GroupKey = e => e.IsProtected.ToYesNo(),
                    Compare = (a, b) => a.IsProtected.CompareTo(b.IsProtected)
                },
                new(ColumnId.RegistryKeyName, "Registry key", 160)
                {
                    GroupKey = e => e.RegistryKeyName ?? Localisable.Empty,
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.RegistryKeyName ?? string.Empty, b.RegistryKeyName ?? string.Empty)
                },
                new(ColumnId.Guid, "Product code", 220)
                {
                    GroupKey = e => e.BundleProviderKey.IsEmpty() ? Localisable.GuidMissing : Localisable.GuidFound,
                    Compare = (a, b) => a.BundleProviderKey.CompareTo(b.BundleProviderKey)
                },
                new(ColumnId.About, "About URL", 150)
                {
                    GroupKey = e => e.GetAboutUri()?.Host ?? Localisable.Empty,
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.AboutUrl ?? string.Empty, b.AboutUrl ?? string.Empty)
                },
                new(ColumnId.CustomNote, "Custom note", 150)
                {
                    GroupKey = e => e.CustomNote ?? Localisable.Empty,
                    Compare = (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.CustomNote ?? string.Empty, b.CustomNote ?? string.Empty)
                }
            };

            // Rating column is only shown when user ratings are enabled (same as the original frontend).
            columns.First(x => x.Id == ColumnId.Rating).Visible = Settings.Default.MiscUserRatings;
            return columns;
        }

        public static string GetUninstallString(ApplicationUninstallerEntry entry)
        {
            return CleanupUninstallString(entry.UninstallString);
        }

        public static string GetQuietUninstallString(ApplicationUninstallerEntry entry)
        {
            return CleanupUninstallString(entry.QuietUninstallString);
        }

        public static string CleanupUninstallString(string? uninstallString)
        {
            if (uninstallString == null) return string.Empty;
            if (uninstallString.StartsWith(UninstallStringTrimString, StringComparison.OrdinalIgnoreCase))
            {
                var trimmed = uninstallString.Substring(UninstallStringTrimString.Length);
                var closingQuote = trimmed.IndexOf('"');
                if (closingQuote >= 0)
                    trimmed = trimmed.Remove(closingQuote, 1);
                return trimmed;
            }

            return uninstallString;
        }

        public static string GetFirstCharGroupKey(ApplicationUninstallerEntry entry)
        {
            if (entry.DisplayName == null) return Localisable.Empty;
            var character = entry.DisplayName.StripAccents().FirstOrDefault(x => !char.IsWhiteSpace(x));
            return character == default ? Localisable.Empty : char.ToUpperInvariant(character).ToString();
        }

        public static string GetVersionGroupKey(ApplicationUninstallerEntry entry)
        {
            if (string.IsNullOrEmpty(entry.DisplayVersion)) return CommonStrings.Unknown;
            var dotIndex = entry.DisplayVersion.IndexOf('.');
            return dotIndex > 0 ? entry.DisplayVersion.Substring(0, dotIndex) + ".x" : entry.DisplayVersion;
        }

        public static string GetRatingGroupKey(ApplicationUninstallerEntry entry)
        {
            if (!Settings.Default.MiscUserRatings || string.IsNullOrEmpty(entry.RatingId))
                return Localisable.NotAvailable;
            var rating = Core.RatingService.Instance.GetRatingById(entry.RatingId);
            if (rating.MyRating.HasValue)
                return string.Format("Your rating: {0}", Functions.Ratings.RatingEntry.ToRating(rating.MyRating.Value));
            if (rating.AverageRating.HasValue)
                return string.Format("Average rating: {0}", Functions.Ratings.RatingEntry.ToRating(rating.AverageRating.Value));
            return CommonStrings.Unknown;
        }

        private static int CompareRating(ApplicationUninstallerEntry a, ApplicationUninstallerEntry b)
        {
            var ra = GetRatingSortValue(a);
            var rb = GetRatingSortValue(b);
            return ra.CompareTo(rb);
        }

        private static int GetRatingSortValue(ApplicationUninstallerEntry entry)
        {
            if (string.IsNullOrEmpty(entry.RatingId)) return int.MinValue;
            var rating = Core.RatingService.Instance.GetRatingById(entry.RatingId);
            return rating.MyRating ?? rating.AverageRating ?? int.MinValue + 1;
        }

        public static string GetIntegrityText(ApplicationUninstallerEntry entry)
        {
            var missingRegistry = entry.IsOrphaned || !entry.IsRegistered;
            var missingUninstaller = !entry.IsValid;
            if (missingRegistry && missingUninstaller)
                return Localisable.IntegrityColumn_Invalid + ", " + Localisable.IntegrityColumn_Unregistered;
            if (missingRegistry) return Localisable.IntegrityColumn_Unregistered;
            if (missingUninstaller) return Localisable.IntegrityColumn_Invalid;
            return Localisable.IntegrityColumn_Good;
        }

        public static string GetCertificateText(ApplicationUninstallerEntry entry)
        {
            if (entry == null) return Localisable.Empty;
            if (!Settings.Default.AdvancedTestCertificates) return CommonStrings.Unknown;
            var result = entry.IsCertificateValid(true);
            if (!result.HasValue) return Localisable.CertificateColumn_NotFound;
            return result.Value ? Localisable.CertificateColumn_Verified : Localisable.CertificateColumn_Unverified;
        }

        public static string FormatGuid(Guid guid)
        {
            return guid.IsEmpty() ? string.Empty : $"{guid:B}".ToUpperInvariant();
        }

        private static string GetFuzzyDirectory(string? fullCommand)
        {
            if (string.IsNullOrEmpty(fullCommand)) return Localisable.Empty;
            if (fullCommand.StartsWith("msiexec", StringComparison.OrdinalIgnoreCase)
                || fullCommand.Contains("msiexec.exe", StringComparison.OrdinalIgnoreCase))
                return "MsiExec";
            try
            {
                if (fullCommand.Contains('\\'))
                {
                    string strOut;
                    try
                    {
                        strOut = ProcessTools.SeparateArgsFromCommand(fullCommand).FileName;
                    }
                    catch
                    {
                        strOut = fullCommand;
                    }

                    strOut = Path.GetDirectoryName(strOut) ?? string.Empty;
                    strOut = PathTools.GetPathUpToLevel(strOut, 1, false);
                    if (strOut.IsNotEmpty())
                        return PathTools.PathToNormalCase(strOut);
                }
            }
            catch
            {
                // ignored
            }

            return Localisable.Empty;
        }
    }
}
