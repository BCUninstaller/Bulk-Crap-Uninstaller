using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman.Tools;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>Avalonia port of Functions.Tools.UpdateGrabber (same update feed and prompts).</summary>
    public static class UpdateService
    {
        public const string LatestReleaseUrl = "https://github.com/Klocman/Bulk-Crap-Uninstaller/releases/latest";

        public static void Setup()
        {
        }

        public static async Task LookForUpdatesAsync(Window? owner)
        {
            if (!WindowsTools.IsNetworkAvailable())
            {
                await MessageBoxes.NoNetworkConnectedAsync(owner);
                return;
            }

            bool? result = null;
            Version? latestVersion = null;
            var updateResult = result;
            var error = await LoadingDialog.ShowDialogAsync(owner, Localisable.LoadingDialogTitleSearchingForUpdates, _ =>
            {
                updateResult = IsUpdateAvailable(Program.AssemblyVersion, out latestVersion);
            }, false);
            result = updateResult;

            if (error == null)
            {
                switch (result)
                {
                    case null:
                        await MessageBoxes.UpdateFailedAsync("Unknown error", owner);
                        break;
                    case true:
                        await AskAndBeginUpdateAsync(latestVersion!, owner);
                        break;
                    case false:
                        await MessageBoxes.UpdateUptodateAsync(owner);
                        break;
                }
            }
            else if (error is not OperationCanceledException)
            {
                await MessageBoxes.UpdateFailedAsync(error.Message, owner);
            }
        }

        public static async Task AskAndBeginUpdateAsync(Version latestVersion, Window? owner = null)
        {
            if (await MessageBoxes.UpdateAskToDownloadAsync(latestVersion, owner))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(LatestReleaseUrl) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Program.IsRestarting = false;
                    Console.WriteLine(ex);
                    await MessageBoxes.UpdateFailedAsync(ex.Message, owner);
                }
            }
        }

        public static void AutoUpdate(Func<bool> canDisplayMessage, Action<Version> updateFoundCallback)
        {
            if (Settings.Default.MiscCheckForUpdates && WindowsTools.IsNetworkAvailable())
            {
                new Thread(() =>
                {
                    if (IsUpdateAvailable(Program.AssemblyVersion, out var updateVersion) == true)
                    {
                        while (!canDisplayMessage())
                            Thread.Sleep(100);
                        try
                        {
                            updateFoundCallback(updateVersion);
                        }
                        catch
                        {
                            // ignored
                        }
                    }
                })
                { Name = "UpdateCheck_Thread", IsBackground = true }.Start();
            }
        }

        public static Version? CheckLatestVersion()
        {
            var url = GetFinalRedirect(LatestReleaseUrl);
            if (url != null)
            {
                var i = url.LastIndexOf('/');
                var tag = url.Substring(i).TrimStart('/', 'v');
                if (Version.TryParse(tag, out var version))
                    return version;
            }

            return null;
        }

        public static bool? IsUpdateAvailable(Version currentVersion, out Version? updateVersion)
        {
            updateVersion = null;
            try
            {
                var latestVersion = CheckLatestVersion();
                if (latestVersion == null)
                {
                    throw new WebException("Failed to get version from URL");
                }
                else if (latestVersion > currentVersion)
                {
                    updateVersion = latestVersion;
                    Console.WriteLine("A new version is available: " + latestVersion);
                    return true;
                }
                else
                {
                    Console.WriteLine("The current version is the latest");
                    return false;
                }
            }
            catch (Exception e)
            {
                Console.WriteLine("Failed to check for new versions: " + e.Message);
                return null;
            }
        }

        private static string? GetFinalRedirect(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;
            try
            {
                using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true });
                client.Timeout = new TimeSpan(0, 0, 10);
                using var response = client.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
                var result = response.Result.RequestMessage?.RequestUri;
                return result?.ToString();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"GetFinalRedirect failed for url=[{url}] with exception: {ex}");
                return null;
            }
        }
    }
}
