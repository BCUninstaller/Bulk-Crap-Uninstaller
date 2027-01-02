using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.Ratings;
using BulkCrapUninstaller.Properties;
using Klocman.Localising;
using Klocman.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>
    ///     Avalonia port of RatingManagerWrapper: manages the rating cache, remote updates and rating popups.
    /// </summary>
    public sealed class RatingService
    {
        public static RatingService Instance { get; } = new();

        private readonly UninstallerRatingManager _ratingManager = new(Settings.Default.MiscUserId);

        public event EventHandler? RatingsUpdated;

        private RatingService()
        {
        }

        public RatingEntry GetRatingById(string ratingId)
        {
            if (string.IsNullOrEmpty(ratingId)) return RatingEntry.NotAvailable;
            if (!Settings.Default.MiscUserRatings) return RatingEntry.NotAvailable;
            return _ratingManager.GetRating(ratingId);
        }

        public RatingEntry GetRatingFor(ApplicationUninstallerEntry entry)
        {
            if (string.IsNullOrEmpty(entry?.RatingId)) return RatingEntry.NotAvailable;
            if (!Settings.Default.MiscUserRatings) return RatingEntry.NotAvailable;
            return _ratingManager.GetRating(entry.RatingId);
        }

        public bool HasRemoteRatings => _ratingManager.RemoteRatingCount > 0;

        public void InitializeRatings()
        {
            if (Settings.Default.MiscUserRatings)
            {
                new Thread(() =>
                {
                    try
                    {
                        _ratingManager.DeserializeCache(Program.AssemblyLocation);
                    }
                    catch (Exception ex)
                    {
                        FlushRatings();
                        Console.WriteLine(ex);
                    }

                    if (_ratingManager.RemoteRatingCount > 0 &&
                        (DateTime.Now - Settings.Default.MiscRatingCacheDate).Duration() < Settings.Default._CacheUpdateRate)
                    {
                        RaiseUpdated();
                        return;
                    }

                    if (!WindowsTools.IsNetworkAvailable())
                    {
                        RaiseUpdated();
                        return;
                    }

                    try
                    {
                        _ratingManager.FetchRatings();
                        Settings.Default.MiscRatingCacheDate = DateTime.Now;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex);
                    }

                    RaiseUpdated();
                })
                { IsBackground = true, Name = "ProcessRatingInit_Thread" }.Start();
            }
            else
            {
                FlushRatings();
            }
        }

        public void ProcessGatheredRatings()
        {
            if (Settings.Default.MiscUserRatings)
            {
                new Thread(() =>
                {
                    try
                    {
                        _ratingManager.UploadRatings();
                    }
                    catch
                    {
                        // ignored
                    }

                    try
                    {
                        _ratingManager.SerializeCache(Program.AssemblyLocation);
                    }
                    catch
                    {
                        FlushRatings();
                    }
                })
                { IsBackground = false, Name = "ProcessRatingDispose_Thread" }.Start();
            }
            else
            {
                FlushRatings();
            }
        }

        public async Task RateEntriesAsync(Window? owner, System.Collections.Generic.IReadOnlyList<ApplicationUninstallerEntry> entries)
        {
            if (!Settings.Default.MiscUserRatings)
            {
                await MessageBoxes.RatingsDisabledAsync(owner);
                return;
            }

            if (entries.Count == 0 || entries.All(x => string.IsNullOrEmpty(x.RatingId)))
            {
                await MessageBoxes.RatingUnavailableAsync(owner);
                return;
            }

            var title = entries.Count == 1
                ? entries[0].DisplayName
                : string.Format(CultureInfo.CurrentCulture, Localisable.RateTitle_Counted, entries.Count);
            var result = await RatingPopup.ShowRateDialogAsync(owner, title);
            if (result == UninstallerRating.Unknown)
                return;

            foreach (var entry in entries.Where(x => !string.IsNullOrEmpty(x.RatingId)))
                _ratingManager.SetMyRating(entry.RatingId, result);

            RaiseUpdated();
        }

        private void FlushRatings()
        {
            try
            {
                _ratingManager.ClearRatings();
                UninstallerRatingManager.DeleteCache(Program.AssemblyLocation);
            }
            catch
            {
                // ignored
            }

            try
            {
                Settings.Default.MiscRatingCacheDate = DateTime.MinValue;
            }
            catch
            {
                // ignored
            }
        }

        private void RaiseUpdated()
        {
            Dispatcher.UIThread.Post(() => RatingsUpdated?.Invoke(this, EventArgs.Empty));
        }
    }
}
