using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BulkCrapUninstaller.Functions;
using Klocman.Tools;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>Avalonia port of MainWindow.OpenUrls (network check + confirmation + error dialogs).</summary>
    public static class UrlOpener
    {
        public static async Task OpenUrlsAsync(Window? owner, IEnumerable<Uri> urls)
        {
            if (!WindowsTools.IsNetworkAvailable())
            {
                await MessageBoxes.NoNetworkConnectedAsync(owner);
                return;
            }

            var urlList = urls as IList<Uri> ?? urls.ToList();
            if (await MessageBoxes.OpenUrlsMessageBoxAsync(urlList.Count, owner))
            {
                try
                {
                    foreach (var url in urlList)
                        Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
                }
                catch (Exception e)
                {
                    await MessageBoxes.OpenUrlErrorAsync(e, owner);
                }
            }
        }

        public static Task OpenUrlAsync(Window? owner, string url)
        {
            return OpenUrlsAsync(owner, new[] { new Uri(url) });
        }
    }
}
