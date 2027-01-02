using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BulkCrapUninstaller.Avalonia.Views;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.IO;
using Klocman.Native;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>
    ///     Avalonia port of Functions.AppUninstaller. All uninstall, junk removal, MSI, directory uninstall and modify
    ///     flows are identical to the WinForms version; only the dialogs are now Avalonia windows and asynchronous.
    /// </summary>
    internal sealed class AppUninstallerService
    {
        private readonly Action _initiateListRefresh;
        private readonly Action<bool> _lockApplication;
        private readonly Action<bool> _visibleCallback;
        private readonly Window? _owner;
        private readonly Settings _settings = Settings.Default;
        private readonly object _uninstallLock = new();

        /// <summary>
        ///     Uninstall tasks will wait until this is released to continue. Keep it short to prevent ui unresponsiveness.
        /// </summary>
        public readonly object PublicUninstallLock = new();

        private static readonly int MyProcessId = Environment.ProcessId;

        internal AppUninstallerService(Action listRefreshCallback, Action<bool> applicationLockCallback, Action<bool> visibleCallback, Window? owner)
        {
            _initiateListRefresh = listRefreshCallback ?? throw new ArgumentNullException(nameof(listRefreshCallback));
            _lockApplication = applicationLockCallback ?? throw new ArgumentNullException(nameof(applicationLockCallback));
            _visibleCallback = visibleCallback;
            _owner = owner;
        }

        /// <summary>Returns false if export failed, else true.</summary>
        public static async Task<bool> ExportUninstallersAsync(IEnumerable<ApplicationUninstallerEntry> itemsToExport, string filename, Window? owner = null)
        {
            var items = itemsToExport as List<ApplicationUninstallerEntry> ?? itemsToExport.ToList();
            if (items.Count <= 0)
                return false;
            try
            {
                ApplicationEntrySerializer.SerializeApplicationEntries(filename, items);
            }
            catch (Exception ex)
            {
                await MessageBoxes.ExportFailedAsync(ex.Message, owner);
                return false;
            }

            return true;
        }

        internal static int[] GetRelatedProcessIds(IEnumerable<ApplicationUninstallerEntry> entries, bool doNotKillSteam)
        {
            var filters = entries.SelectMany(e => new[] { e.InstallLocation, e.UninstallerLocation })
                .Where(s => !string.IsNullOrEmpty(s)).Distinct().ToArray();
            return GetRelatedProcessIds(filters, doNotKillSteam);
        }

        private static int[] GetRelatedProcessIds(string[] filters, bool doNotKillSteam)
        {
            var idsToCheck = new List<int>();
            foreach (var pr in Process.GetProcesses())
            {
                try
                {
                    if (pr.Id == MyProcessId || pr.HasExited)
                        continue;
                    if (doNotKillSteam && pr.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var mainModule = pr.MainModule;
                    if (mainModule == null || string.IsNullOrEmpty(mainModule.FileName) ||
                        mainModule.FileName.StartsWith(WindowsTools.GetEnvironmentPath(CSIDL.CSIDL_SYSTEM), StringComparison.OrdinalIgnoreCase))
                        continue;

                    var filenames = pr.Modules.Cast<ProcessModule>()
                        .Select(x => x.FileName)
                        .Where(s => !string.IsNullOrEmpty(s))
                        .Distinct();

                    if (filenames.Any(filename => filters.Any(filter =>
                    {
                        if (string.IsNullOrEmpty(filename) || string.IsNullOrEmpty(filter))
                            return false;
                        if (!Path.IsPathRooted(filename))
                            return false;
                        return filename.StartsWith(filter, StringComparison.OrdinalIgnoreCase);
                    })))
                    {
                        idsToCheck.Add(pr.Id);
                    }
                }
                catch
                {
                    // Ignore invalid processes
                }
            }

            return idsToCheck.ToArray();
        }

        internal static async Task<bool> CheckForRunningProcessesAsync(string[] filters, bool doNotKillSteam, Window? owner = null)
        {
            var idsToCheck = GetRelatedProcessIds(filters, doNotKillSteam);
            if (idsToCheck.Length > 0)
            {
                if (!await ProcessWaiterWindow.ShowDialogAsync(owner, idsToCheck, false))
                    return false;
            }

            return true;
        }

        private static Task<bool> CheckForRunningProcessesBeforeUninstallAsync(IEnumerable<ApplicationUninstallerEntry> entries, bool doNotKillSteam, Window? owner)
        {
            var filters = entries.SelectMany(e => new[] { e.InstallLocation, e.UninstallerLocation })
                .Where(s => !string.IsNullOrEmpty(s)).Distinct().ToArray();
            return CheckForRunningProcessesAsync(filters, doNotKillSteam, owner);
        }

        private static Task<bool> CheckForRunningProcessesBeforeCleanupAsync(IEnumerable<IJunkResult> entries, Window? owner)
        {
            var filters = entries.OfType<FileSystemJunk>()
                .Select(x => x.Path.FullName)
                .Distinct().ToArray();
            return CheckForRunningProcessesAsync(filters, false, owner);
        }

        public static IEnumerable<ApplicationUninstallerEntry> GetApplicationsFromProcess(
            IEnumerable<ApplicationUninstallerEntry> allApplications, Process targetProcess)
        {
            if (targetProcess == null) throw new ArgumentNullException(nameof(targetProcess));
            if (targetProcess.MainModule?.FileName == null) throw new ArgumentException("MainModule is null");
            var mainFilename = targetProcess.MainModule.FileName;
            return from app in allApplications
                   where
                       (app.IsInstallLocationValid() &&
                        mainFilename.Contains(app.InstallLocation, StringComparison.InvariantCultureIgnoreCase))
                       ||
                       (!string.IsNullOrEmpty(app.UninstallerLocation) &&
                        mainFilename.Contains(app.UninstallerLocation, StringComparison.InvariantCultureIgnoreCase))
                   select app;
        }

        public async Task RunUninstallAsync(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers,
            IEnumerable<ApplicationUninstallerEntry> allUninstallers, bool quiet)
        {
            if (!await TryGetUninstallLockAsync()) return;
            var listRefreshNeeded = false;
            try
            {
                var targetList = new List<ApplicationUninstallerEntry>(selectedUninstallers);
                var allUninstallerList = allUninstallers as IList<ApplicationUninstallerEntry> ?? allUninstallers.ToList();
                if (!_settings.AdvancedDisableProtection)
                {
                    var protectedTargets = targetList.Where(x => x.IsProtected).ToList();
                    if (await MessageBoxes.ProtectedItemsWarningQuestionAsync(protectedTargets.Select(x => x.DisplayName).ToArray(), _owner) ==
                        MessageBoxes.PressedButton.Cancel)
                        return;
                    targetList.RemoveAll(x => x.IsProtected);
                }

                if (targetList.Any())
                {
                    _lockApplication(true);
                    IReadOnlyList<BulkUninstallEntry>? taskEntries;
                    taskEntries = await BeginUninstallTaskWizard.ShowDialogAsync(_owner, targetList, allUninstallerList.ToList(), quiet);
                    if (taskEntries == null || taskEntries.Count == 0)
                        return;

                    _visibleCallback(false);
                    // No turning back at this point (kind of)
                    listRefreshNeeded = true;
                    if (_settings.MessagesRestorePoints != YesNoAsk.No)
                    {
                        try
                        {
                            await SystemRestoreService.BeginSysRestoreAsync(taskEntries.Count, true, _owner);
                        }
                        catch (Exception exception)
                        {
                            await MessageBoxes.GenericErrorAsync(_owner, exception);
                        }
                    }

                    if (_settings.ExternalEnable && _settings.ExternalPreCommands.IsNotEmpty())
                    {
                        await LoadingDialog.ShowDialogAsync(_owner, Localisable.LoadingDialogTitlePreUninstallCommands,
                            controller => { RunExternalCommands(_settings.ExternalPreCommands, controller, _owner); }, false);
                    }

                    var status = UninstallManager.CreateBulkUninstallTask(taskEntries, GetConfiguration(quiet));
                    status.OneLoudLimit = _settings.UninstallConcurrentOneLoud;
                    status.ConcurrentUninstallerCount = _settings.UninstallConcurrency
                        ? _settings.UninstallConcurrentMaxCount
                        : 1;
                    status.Start();
                    await UninstallProgressWindow.ShowUninstallDialogAsync(_owner, status,
                        entries => SearchForAndRemoveJunkAsync(entries, allUninstallerList));
                    var junkRemoveTargetsQuery = from bulkUninstallEntry in status.AllUninstallersList
                                                 where bulkUninstallEntry.CurrentStatus == UninstallStatus.Completed
                                                       || bulkUninstallEntry.CurrentStatus == UninstallStatus.Invalid
                                                       || (bulkUninstallEntry.CurrentStatus == UninstallStatus.Skipped
                                                           && !bulkUninstallEntry.UninstallerEntry.RegKeyStillExists())
                                                 select bulkUninstallEntry.UninstallerEntry;
                    if (await MessageBoxes.LookForJunkQuestionAsync(_owner))
                        await SearchForAndRemoveJunkAsync(junkRemoveTargetsQuery, allUninstallerList);
                    if (_settings.ExternalEnable && _settings.ExternalPostCommands.IsNotEmpty())
                    {
                        await LoadingDialog.ShowDialogAsync(_owner, Localisable.LoadingDialogTitlePostUninstallCommands,
                            controller => { RunExternalCommands(_settings.ExternalPostCommands, controller, _owner); }, false);
                    }
                }
                else
                {
                    await MessageBoxes.NoUninstallersSelectedInfoAsync(_owner);
                }
            }
            catch (ObjectDisposedException ex)
            {
                Console.WriteLine(ex);
            }
            finally
            {
                SystemRestoreService.EndSysRestore();
                ReleaseUninstallLock();
                _lockApplication(false);
                _visibleCallback(true);
                if (listRefreshNeeded)
                    _initiateListRefresh();
            }
        }

        public static IEnumerable<T> SortIntelligently<T>(IEnumerable<T> entries, Func<T, BulkUninstallEntry> entryGetter)
        {
            var query = from x in entries
                        let item = entryGetter(x)
                        orderby
                            // For safety always run simple deletes last so that actual uninstallers have a chance to run
                            item.UninstallerEntry.UninstallerKind == UninstallerType.SimpleDelete ascending,
                            // Always run loud first so later user can have some time to watch cat pics
                            item.IsSilentPossible ascending,
                            // Updates usually get uninstalled by their parent uninstallers
                            item.UninstallerEntry.IsUpdate ascending,
                            // SysCmps and Protected usually get uninstalled by their parent, user-visible uninstallers
                            item.UninstallerEntry.SystemComponent ascending,
                            item.UninstallerEntry.IsProtected ascending,
                            // Calculate number of digits (Floor of Log10 + 1) and divide it by 4 to create buckets of sizes
                            Math.Round(Math.Floor(Math.Log10(Math.Max(1, item.UninstallerEntry.EstimatedSize.GetKbSize(true))) + 1) / 4) descending,
                            // Prioritize Msi uninstallers because they tend to take the longest
                            item.UninstallerEntry.UninstallerKind == UninstallerType.Msiexec descending,
                            // Final sorting to get things deterministic
                            item.UninstallerEntry.EstimatedSize.GetKbSize(true) descending
                        select x;
            return query;
        }

        public static IEnumerable<BulkUninstallEntry> SortIntelligently(List<BulkUninstallEntry> taskEntries)
        {
            return SortIntelligently(taskEntries, entry => entry);
        }

        public async Task AdvancedUninstallAsync(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers,
            IEnumerable<ApplicationUninstallerEntry> allUninstallers)
        {
            if (!await TryGetUninstallLockAsync()) return;
            var listRefreshNeeded = false;
            try
            {
                _lockApplication(true);
                listRefreshNeeded = await SearchForAndRemoveJunkAsync(selectedUninstallers, allUninstallers);
            }
            finally
            {
                ReleaseUninstallLock();
                _lockApplication(false);
                if (listRefreshNeeded)
                    _initiateListRefresh();
            }
        }

        /// <summary>
        ///     Returns true if things were actually removed, false if user cancelled the operation.
        /// </summary>
        private async Task<bool> SearchForAndRemoveJunkAsync(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers,
            IEnumerable<ApplicationUninstallerEntry> allUninstallers)
        {
            var junk = new List<IJunkResult>();
            var allUninstallerList = allUninstallers as IList<ApplicationUninstallerEntry> ?? allUninstallers.ToList();
            var error = await LoadingDialog.ShowDialogAsync(_owner, Localisable.LoadingDialogTitleLookingForJunk,
                dialogInterface =>
                {
                    var allValidUninstallers = allUninstallerList.Where(y => y.RegKeyStillExists()).ToList();
                    dialogInterface.SetSubProgressVisible(true);
                    junk.AddRange(JunkManager.FindJunk(selectedUninstallers, allValidUninstallers, x =>
                    {
                        if (x.TotalCount <= 1)
                        {
                            // Don't update the title label to uninstaller name when there's only one uninstaller
                            dialogInterface.SetMaximum(-1);
                        }
                        else
                        {
                            dialogInterface.SetMaximum(x.TotalCount);
                            dialogInterface.SetProgress(x.CurrentCount, x.Message);
                        }

                        var inner = x.Inner;
                        if (inner != null)
                        {
                            dialogInterface.SetSubMaximum(inner.TotalCount);
                            dialogInterface.SetSubProgress(inner.CurrentCount, inner.Message);
                        }
                        else
                        {
                            dialogInterface.SetSubMaximum(-1);
                            dialogInterface.SetSubProgress(0, string.Empty);
                        }

                        if (dialogInterface.Abort)
                            throw new OperationCanceledException();
                    }));
                });
            if (error != null)
            {
                if (error is not OperationCanceledException)
                    await MessageBoxes.GenericErrorAsync(_owner, error);
                return false;
            }

            return await ShowJunkWindowAsync(junk);
        }

        private async Task<bool> ShowJunkWindowAsync(List<IJunkResult> junk)
        {
            if (!junk.Any(x => _settings.MessagesShowAllBadJunk || x.Confidence.GetRawConfidence() >= 0))
            {
                await MessageBoxes.NoJunkFoundInfoAsync(_owner);
                return false;
            }

            var selectedJunk = await JunkRemoveWindow.ShowDialogAsync(_owner, junk);
            if (selectedJunk == null || selectedJunk.Count == 0) return false;

            if (!await CheckForRunningProcessesBeforeCleanupAsync(selectedJunk, _owner)) return false;

            // Removing the junk
            await LoadingDialog.ShowDialogAsync(_owner, Localisable.LoadingDialogTitleRemovingJunk, controller =>
            {
                var top = selectedJunk.Count;
                controller.SetMaximum(top);
                var itemsRemoved = 0; // current value
                var sortedJunk = from item in selectedJunk
                                     // Run commands before deleting any files or reg keys to avoid missing files
                                 orderby item is RunProcessJunk descending,
                                     // Need to stop and unregister service before deleting its exe
                                     item is StartupJunkNode descending
                                     select item;
                foreach (var junkNode in sortedJunk)
                {
                    controller.SetProgress(itemsRemoved++);
                    if (_settings.AdvancedSimulate)
                    {
                        Thread.Sleep(100);
                    }
                    else
                    {
                        try
                        {
                            junkNode.Delete();
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine("Exception while removing junk: " + ex);
                        }
                    }
                }
            }, false);
            return true;
        }

        public async Task SearchForAndRemoveProgramFilesJunkAsync(IEnumerable<ApplicationUninstallerEntry> allUninstallers)
        {
            if (!await TryGetUninstallLockAsync()) return;
            try
            {
                _lockApplication(true);
                var junk = new List<IJunkResult>();
                var allList = allUninstallers.ToList();
                var error = await LoadingDialog.ShowDialogAsync(_owner, Localisable.LoadingDialogTitleLookingForJunk,
                    x => junk.AddRange(JunkManager.FindProgramFilesJunk(allList.Where(y => y.RegKeyStillExists()).ToList())), false);
                if (error != null)
                {
                    if (error is not OperationCanceledException)
                        await MessageBoxes.GenericErrorAsync(_owner, error);
                }
                else
                {
                    await ShowJunkWindowAsync(junk);
                }
            }
            catch (ObjectDisposedException)
            {
                // ignored
            }
            finally
            {
                ReleaseUninstallLock();
                _lockApplication(false);
            }
        }

        public async Task UninstallUsingMsiAsync(MsiUninstallModes mode, IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            if (!await TryGetUninstallLockAsync()) return;
            var listRefreshNeeded = false;
            try
            {
                _lockApplication(true);
                var results = selectedUninstallers.Take(2).ToList();
                if (results.Count != 1)
                {
                    await MessageBoxes.CanSelectOnlyOneItemInfoAsync(_owner);
                    return;
                }

                var selected = results.First();
                if (!_settings.AdvancedDisableProtection && selected.IsProtected)
                {
                    await MessageBoxes.ProtectedItemErrorAsync(selected.DisplayName, _owner);
                    return;
                }

                if (selected.BundleProviderKey.IsEmpty())
                {
                    await MessageBoxes.UninstallMsiGuidMissingAsync(_owner);
                    return;
                }

                if (!await CheckForRunningProcessesBeforeUninstallAsync(new[] { selected }, true, _owner))
                    return;
                try
                {
                    selected.UninstallUsingMsi(mode, _settings.AdvancedSimulate);
                    listRefreshNeeded = true;
                }
                catch (Exception ex)
                {
                    await MessageBoxes.GenericErrorAsync(_owner, ex);
                }
            }
            finally
            {
                ReleaseUninstallLock();
                _lockApplication(false);
                if (listRefreshNeeded)
                    _initiateListRefresh();
            }
        }

        public async Task UninstallFromDirectoryAsync(IEnumerable<ApplicationUninstallerEntry> allUninstallers)
        {
            if (!await TryGetUninstallLockAsync()) return;
            var listRefreshNeeded = false;
            var applicationUninstallerEntries = allUninstallers as IList<ApplicationUninstallerEntry> ?? allUninstallers.ToList();
            try
            {
                var result = await MessageBoxes.SelectFolderAsync(Localisable.UninstallFromDirectory_FolderBrowse, _owner);
                if (result == null) return;
                var items = new List<ApplicationUninstallerEntry>();
                await LoadingDialog.ShowDialogAsync(_owner, Localisable.UninstallFromDirectory_ScanningTitle,
                    _ => items.AddRange(DirectoryFactory.TryCreateFromDirectory(new DirectoryInfo(result), Array.Empty<string>())), false);
                if (items.Count == 0)
                    items.AddRange(applicationUninstallerEntries.Where(x => PathTools.PathsEqual(result, x.InstallLocation)));
                if (items.Count == 0)
                {
                    await MessageBoxes.UninstallFromDirectoryNothingFoundAsync(_owner);
                }
                else
                {
                    foreach (var item in items.ToList())
                    {
                        if (item.UninstallPossible && item.UninstallerKind != UninstallerType.SimpleDelete &&
                            await MessageBoxes.UninstallFromDirectoryUninstallerFoundAsync(item.DisplayName, item.UninstallString, _owner))
                        {
                            try { item.RunUninstaller(false, Settings.Default.AdvancedSimulate).WaitForExit(60000); }
                            catch (Exception ex) { await MessageBoxes.GenericErrorAsync(_owner, ex); }
                            items.Remove(item);
                            listRefreshNeeded = true;
                        }
                        else
                        {
                            var found = applicationUninstallerEntries.Where(
                                x => PathTools.PathsEqual(item.InstallLocation, x.InstallLocation)).ToList();
                            if (!found.Any()) continue;
                            items.Remove(item);
                            foreach (var entry in found)
                            {
                                if (entry.UninstallPossible && entry.UninstallerKind != UninstallerType.SimpleDelete &&
                                    await MessageBoxes.UninstallFromDirectoryUninstallerFoundAsync(entry.DisplayName, entry.UninstallString, _owner))
                                {
                                    try { entry.RunUninstaller(false, Settings.Default.AdvancedSimulate).WaitForExit(60000); }
                                    catch (Exception ex) { await MessageBoxes.GenericErrorAsync(_owner, ex); }
                                    listRefreshNeeded = true;
                                }
                                else
                                {
                                    items.Add(entry);
                                }
                            }
                        }
                    }

                    await AdvancedUninstallAsync(items, applicationUninstallerEntries.Where(
                        x => !items.Any(y => PathTools.PathsEqual(y.InstallLocation, x.InstallLocation))));
                }
            }
            finally
            {
                ReleaseUninstallLock();
                _lockApplication(false);
                if (listRefreshNeeded)
                    _initiateListRefresh();
            }
        }

        /// <summary>Ask to self uninstall and do so if user agrees, else return and do nothing.</summary>
        internal async Task AskToSelfUninstallAsync()
        {
            if (await MessageBoxes.SelfUninstallQuestionAsync(_owner))
            {
                if (!await TryGetUninstallLockAsync()) return;
                try
                {
                    var fullPath = MessageBoxes.GetBundledFilePath("unins000.exe");
                    if (fullPath != null)
                    {
                        Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true });
                        Environment.Exit(0);
                    }
                }
                catch (Exception ex)
                {
                    await MessageBoxes.GenericErrorAsync(_owner, ex);
                }
                finally
                {
                    ReleaseUninstallLock();
                }
            }
        }

        private BulkUninstallConfiguration GetConfiguration(bool quiet)
        {
            return new BulkUninstallConfiguration(_settings.AdvancedDisableProtection, quiet, _settings.AdvancedSimulate,
                _settings.QuietAutoKillStuck, _settings.QuietRetryFailedOnce);
        }

        private void ReleaseUninstallLock()
        {
            try { Monitor.Exit(PublicUninstallLock); } catch (SynchronizationLockException) { }
            try { Monitor.Exit(_uninstallLock); } catch (SynchronizationLockException) { }
        }

        private static void RunExternalCommands(string commands, LoadingController controller, Window? owner)
        {
            var lines = commands.SplitNewlines(StringSplitOptions.RemoveEmptyEntries);
            controller.SetMaximum(lines.Length);
            for (var i = 0; i < lines.Length; i++)
            {
                controller.SetProgress(i);
                var line = lines[i];
                try
                {
                    var filename = ProcessTools.SeparateArgsFromCommand(line);
                    filename.FileName = Path.GetFullPath(filename.FileName);
                    if (!File.Exists(filename.FileName))
                        throw new IOException(Localisable.Error_FileNotFound);
                    filename.ToProcessStartInfo().StartAndWait();
                }
                catch (Exception ex)
                {
                    Console.WriteLine("External command failed: " + line + " -> " + ex);
                }
            }
        }

        /// <summary>
        ///     Attempt to get the lock and display error popup if the process fails.
        /// </summary>
        private async Task<bool> TryGetUninstallLockAsync()
        {
            if (Monitor.TryEnter(_uninstallLock))
            {
                Monitor.Enter(PublicUninstallLock);
                return true;
            }

            await MessageBoxes.UninstallAlreadyRunningAsync(_owner);
            return false;
        }

        public static ICollection<ApplicationUninstallerEntry> GetApplicationsFromDirectories(
            IEnumerable<ApplicationUninstallerEntry> allUninstallers, ICollection<DirectoryInfo> results)
        {
            var output = new List<ApplicationUninstallerEntry>();
            var processed = new List<DirectoryInfo>();
            foreach (var dir in results.Distinct(PathTools.PathsEqual).OrderBy(x => x.FullName))
            {
                if (processed.Any(x => x.FullName.Contains(dir.FullName, StringComparison.InvariantCultureIgnoreCase)))
                    continue;
                processed.Add(dir);
            }

            var exceptions = allUninstallers.Where(x => x.InstallLocation != null).ToList();
            var infoAdder = new InfoAdderManager();
            foreach (var dir in processed)
            {
                var items = exceptions.Where(
                    x => x.InstallLocation.Contains(dir.FullName, StringComparison.InvariantCultureIgnoreCase))
                    .ToList();
                if (items.Count > 0)
                {
                    output.AddRange(items);
                    continue;
                }

                var res = DirectoryFactory.TryCreateFromDirectory(dir, exceptions).ToList();
                if (res.Count == 0)
                {
                    _ = MessageBoxes.InfoAsync(
                        string.Format(Localisable.Uninstaller_GetApplicationsFromDirectories_NothingFound_Message, dir.FullName),
                        Localisable.Uninstaller_GetApplicationsFromDirectories_NothingFound_Title, string.Empty, MsgIcon.Warning);
                    continue;
                }

                foreach (var result in res)
                {
                    infoAdder.AddMissingInformation(result);
                    output.Add(result);
                }
            }

            return output;
        }

        public async Task ModifyAsync(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers)
        {
            if (!await TryGetUninstallLockAsync()) return;
            var listRefreshNeeded = false;
            try
            {
                _lockApplication(true);
                var results = selectedUninstallers.Take(2).ToList();
                if (results.Count != 1)
                {
                    await MessageBoxes.CanSelectOnlyOneItemInfoAsync(_owner);
                    return;
                }

                var selected = results.First();
                if (!_settings.AdvancedDisableProtection && selected.IsProtected)
                {
                    await MessageBoxes.ProtectedItemErrorAsync(selected.DisplayName, _owner);
                    return;
                }

                if (string.IsNullOrEmpty(selected.ModifyPath))
                {
                    await MessageBoxes.ModifyCommandMissingAsync(_owner);
                    return;
                }

                if (!await CheckForRunningProcessesBeforeUninstallAsync(new[] { selected }, true, _owner))
                    return;
                try
                {
                    selected.Modify(_settings.AdvancedSimulate);
                    listRefreshNeeded = true;
                }
                catch (Exception ex)
                {
                    await MessageBoxes.GenericErrorAsync(_owner, ex);
                }
            }
            finally
            {
                ReleaseUninstallLock();
                _lockApplication(false);
                if (listRefreshNeeded)
                    _initiateListRefresh();
            }
        }
    }
}
