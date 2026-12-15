/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Klocman.Extensions;
using Klocman.Forms.Tools;

namespace UninstallTools.Factory
{
    internal static class FactoryTools
    {
        internal static readonly TimeSpan DefaultHelperTimeout = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Warning: only use with helpers that output unicode and use 0 as success return code.
        /// </summary>
        internal static string StartHelperAndReadOutput(string filename, string args)
        {
            return StartHelperAndReadOutput(filename, args, DefaultHelperTimeout);
        }

        /// <summary>
        /// Warning: only use with helpers that output unicode and use 0 as success return code.
        /// If the helper does not finish within <paramref name="timeout"/> it is terminated and null is returned.
        /// </summary>
        internal static string StartHelperAndReadOutput(string filename, string args, TimeSpan timeout)
        {
            if (!File.Exists(filename)) return null;

            using (var process = Process.Start(new ProcessStartInfo(filename, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.Unicode
            }))
            {
                if (process == null) return null;

                try
                {
                    var sw = Stopwatch.StartNew();
                    var outputTask = process.StandardOutput.ReadToEndAsync();
                    using (var timeoutCts = new CancellationTokenSource())
                    {
                        var timeoutTask = Task.Delay(timeout, timeoutCts.Token);
                        var completedTask = Task.WhenAny(outputTask, timeoutTask).GetAwaiter().GetResult();
                        timeoutCts.Cancel();

                        if (completedTask != outputTask)
                        {
                            Trace.WriteLine(
                                $"[Performance] Running command {filename} {args} timed out after {sw.ElapsedMilliseconds}ms, terminating it");
                            KillProcess(process);
                            try
                            {
                                // Observe any exception from the abandoned read after the pipe is closed
                                outputTask.Wait(1000);
                            }
                            catch (AggregateException)
                            {
                                // Ignore, the output is discarded after a timeout
                            }
                            return null;
                        }
                    }

                    var output = outputTask.GetAwaiter().GetResult();

                    if (!process.WaitForExit(5000))
                    {
                        Trace.WriteLine(
                            $"[Performance] Running command {filename} {args} closed its output but did not exit, terminating it");
                        KillProcess(process);
                        return null;
                    }

                    Trace.WriteLine($"[Performance] Running command {filename} {args} took {sw.ElapsedMilliseconds}ms");
                    return process.ExitCode == 0 ? output : null;
                }
                catch (Win32Exception ex)
                {
                    PremadeDialogs.GenericError(ex);
                    return null;
                }
            }
        }

        private static void KillProcess(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                Trace.WriteLine(ex);
            }
        }

        internal static IEnumerable<Dictionary<string, string>> ExtractAppDataSetsFromHelperOutput(string helperOutput)
        {
            ICollection<string> allParts = helperOutput.SplitNewlines(StringSplitOptions.None);
            while (allParts.Count > 0)
            {
                var singleAppParts = allParts.TakeWhile(x => !String.IsNullOrEmpty(x)).ToList();
                allParts = allParts.Skip(singleAppParts.Count + 1).ToList();

                if (!singleAppParts.Any())
                    continue;

                yield return singleAppParts.Where(x => x.Contains(':')).ToDictionary(
                    x => x.Substring(0, x.IndexOf(":", StringComparison.Ordinal)).Trim(),
                    x => x.Substring(x.IndexOf(":", StringComparison.Ordinal) + 1).Trim());
            }
        }

        internal static bool CheckIsValid(ApplicationUninstallerEntry target, IEnumerable<Guid> msiProducts)
        {
            if (string.IsNullOrEmpty(target.UninstallerFullFilename))
                return false;

            bool isPathRooted;
            try
            {
                isPathRooted = Path.IsPathRooted(target.UninstallerFullFilename);
            }
            catch (ArgumentException)
            {
                isPathRooted = false;
            }

            if (isPathRooted && File.Exists(target.UninstallerFullFilename))
                return true;

            if (target.UninstallerKind == UninstallerType.Msiexec)
                return msiProducts.Contains(target.BundleProviderKey);

            return !isPathRooted;
        }
    }
}