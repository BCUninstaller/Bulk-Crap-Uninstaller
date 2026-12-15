/*
    Copyright (c) 2026 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;

namespace BulkCrapUninstaller
{
    internal static class InstallationVerifier
    {
        private const string MainAssemblyName = "BCUninstaller";

        /// <summary>
        /// Run before the entry point is JIT-compiled. If a referenced assembly was removed or blocked
        /// (commonly by antivirus software), JIT compilation of Main would fail with an obscure exception,
        /// so check the installation as soon as this assembly is loaded.
        /// </summary>
        [ModuleInitializer]
        internal static void VerifyInstallationOnStartup()
        {
            try
            {
                var entryAssembly = Assembly.GetEntryAssembly();
                if (entryAssembly == null ||
                    !string.Equals(entryAssembly.GetName().Name, MainAssemblyName, StringComparison.OrdinalIgnoreCase))
                    return;

                var brokenAssemblies = FindBrokenAssemblies(entryAssembly, Assembly.Load);
                if (brokenAssemblies.Count == 0)
                    return;

                var message = string.Format(Localisable.StartupVerification_Message,
                    string.Join(Environment.NewLine, brokenAssemblies.ConvertAll(x => " - " + x)));
                MessageBox.Show(message, Localisable.StartupVerification_Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                Environment.Exit(1);
            }
            catch (Exception ex)
            {
                // Verification is best-effort, never prevent startup if the check itself fails
                Console.Error.WriteLine(@"Startup verification failed: " + ex);
            }
        }

        /// <summary>
        /// Recursively check that every assembly referenced by rootAssembly (directly or transitively) can be loaded.
        /// Returns file names of the references that failed to load.
        /// </summary>
        internal static List<string> FindBrokenAssemblies(Assembly rootAssembly, Func<AssemblyName, Assembly> loadAssembly)
        {
            if (rootAssembly == null) throw new ArgumentNullException(nameof(rootAssembly));
            if (loadAssembly == null) throw new ArgumentNullException(nameof(loadAssembly));

            try
            {
                return FindBrokenAssemblies(rootAssembly.GetReferencedAssemblies(), loadAssembly);
            }
            catch (Exception ex) when (IsLoadException(ex))
            {
                return new List<string> { FormatAssemblyFileName(rootAssembly.GetName()) };
            }
        }

        internal static List<string> FindBrokenAssemblies(IEnumerable<AssemblyName> rootReferences, Func<AssemblyName, Assembly> loadAssembly)
        {
            if (rootReferences == null) throw new ArgumentNullException(nameof(rootReferences));
            if (loadAssembly == null) throw new ArgumentNullException(nameof(loadAssembly));

            var results = new List<string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Queue<AssemblyName>();

            foreach (var reference in rootReferences)
                pending.Enqueue(reference);

            while (pending.Count > 0)
            {
                var reference = pending.Dequeue();
                var simpleName = reference?.Name;
                if (string.IsNullOrEmpty(simpleName) || !visited.Add(simpleName))
                    continue;

                Assembly loaded;
                try
                {
                    loaded = loadAssembly(reference);
                }
                catch (Exception ex) when (IsLoadException(ex))
                {
                    loaded = null;
                }

                if (loaded == null)
                {
                    results.Add(FormatAssemblyFileName(reference));
                    continue;
                }

                try
                {
                    foreach (var dependency in loaded.GetReferencedAssemblies())
                        if (!string.IsNullOrEmpty(dependency?.Name) && !visited.Contains(dependency.Name))
                            pending.Enqueue(dependency);
                }
                catch (Exception ex) when (IsLoadException(ex))
                {
                    results.Add(FormatAssemblyFileName(reference));
                }
            }

            return results;
        }

        private static bool IsLoadException(Exception ex) =>
            ex is FileNotFoundException
                or FileLoadException
                or BadImageFormatException
                or IOException
                or UnauthorizedAccessException;

        private static string FormatAssemblyFileName(AssemblyName assemblyName) =>
            (assemblyName?.Name ?? "Unknown") + ".dll";
    }
}
