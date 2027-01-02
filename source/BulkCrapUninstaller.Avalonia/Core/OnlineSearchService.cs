using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Web;
using Avalonia.Controls;
using BulkCrapUninstaller.Functions;
using Klocman.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>Avalonia port of Functions.Tools.OnlineSearchTools (same search URLs and encoding).</summary>
    public static class OnlineSearchService
    {
        public enum SearchSeparatorType
        {
            Plus,
            Escaped
        }

        public static Task SearchGoogleAsync(IReadOnlyList<ApplicationUninstallerEntry> items, Window? owner = null) =>
            SearchOnlineAsync(items, "https://www.google.com/search?q=", GetFullName, SearchSeparatorType.Plus, owner);

        public static Task SearchFilehippoAsync(IReadOnlyList<ApplicationUninstallerEntry> items, Window? owner = null) =>
            SearchOnlineAsync(items, "http://filehippo.com/search?q=", GetTrimmedName, SearchSeparatorType.Plus, owner);

        public static Task SearchSourceforgeAsync(IReadOnlyList<ApplicationUninstallerEntry> items, Window? owner = null) =>
            SearchOnlineAsync(items, "https://sourceforge.net/directory/?q=", GetTrimmedName, SearchSeparatorType.Escaped, owner);

        public static Task SearchFosshubAsync(IReadOnlyList<ApplicationUninstallerEntry> items, Window? owner = null) =>
            SearchOnlineAsync(items, "https://www.fosshub.com/search/", GetTrimmedName, SearchSeparatorType.Escaped, owner);

        public static Task SearchAlternativeToAsync(IReadOnlyList<ApplicationUninstallerEntry> items, Window? owner = null) =>
            SearchOnlineAsync(items, "https://alternativeto.net/browse/search/?q=", GetTrimmedName, SearchSeparatorType.Plus, owner);

        public static Task SearchGithubAsync(IReadOnlyList<ApplicationUninstallerEntry> items, Window? owner = null) =>
            SearchOnlineAsync(items, "https://github.com/search?q=", GetTrimmedName, SearchSeparatorType.Plus, owner);

        public static Task SearchSlantCoAsync(IReadOnlyList<ApplicationUninstallerEntry> items, Window? owner = null) =>
            SearchOnlineAsync(items, "https://www.slant.co/search?query=", GetTrimmedName, SearchSeparatorType.Escaped, owner);

        private static string GetTrimmedName(ApplicationUninstallerEntry entry)
        {
            var displayNameTrimmed = entry.DisplayNameTrimmed;
            return displayNameTrimmed.Length > 3 ? displayNameTrimmed : entry.DisplayName;
        }

        private static string GetFullName(ApplicationUninstallerEntry entry) => entry.DisplayName;

        public static async Task SearchOnlineAsync(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers,
            string searchString, Func<ApplicationUninstallerEntry, string> searchStringGetter,
            SearchSeparatorType spaceReplacement, Window? owner = null)
        {
            if (WindowsTools.IsNetworkAvailable())
            {
                var items = selectedUninstallers
                    .Select(searchStringGetter)
                    .Where(x => !string.IsNullOrEmpty(x))
                    .Select(str =>
                    {
                        switch (spaceReplacement)
                        {
                            case SearchSeparatorType.Plus:
                                return HttpUtility.UrlEncode(str);
                            case SearchSeparatorType.Escaped:
                                return HttpUtility.UrlEncode(str).Replace("+", "%20");
                            default:
                                throw new ArgumentOutOfRangeException(nameof(spaceReplacement), spaceReplacement, null);
                        }
                    })
                    .Select(y => string.Concat(searchString, y))
                    .ToList();

                if (await MessageBoxes.SearchOnlineMessageBoxAsync(items.Count, owner) == MessageBoxes.PressedButton.Yes)
                {
                    try
                    {
                        items.ForEach(x => Process.Start(new ProcessStartInfo(x) { UseShellExecute = true }));
                    }
                    catch (Exception ex)
                    {
                        await MessageBoxes.SearchOnlineErrorAsync(ex, owner);
                    }
                }
            }
            else
            {
                await MessageBoxes.NoNetworkConnectedAsync(owner);
            }
        }
    }
}
