/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using System.Linq;
using System.Security;
using Klocman.Tools;

namespace UninstallTools.Factory
{
    /// <summary>
    /// Detection and leftover helpers for applications installed by Squirrel (Electron auto-updaters).
    /// They live in %LocalAppData%\&lt;Vendor&gt;\&lt;App&gt; and use Update.exe --uninstall as their uninstaller.
    /// </summary>
    public static class SquirrelTools
    {
        public const string UpdateExeFileName = "Update.exe";
        public const string UninstallArgument = "--uninstall";
        public const string PackagesDirectoryName = "packages";
        public const string SquirrelSetupLogName = "SquirrelSetup.log";
        public const string SquirrelShortcutLogName = "Squirrel-Shortcut.log";
        private const string AppDirectoryPattern = "app-*";

        /// <summary>
        /// Check if the command points to Update.exe inside %LocalAppData% and has the --uninstall argument.
        /// e.g. "C:\Users\User\AppData\Local\Discord\Update.exe" --uninstall -s
        /// </summary>
        public static bool IsSquirrelUninstallerCommand(string command)
        {
            if (string.IsNullOrWhiteSpace(command))
                return false;

            if (!ProcessStartCommand.TryParse(command, out var parsed) ||
                string.IsNullOrEmpty(parsed.FileName) ||
                string.IsNullOrEmpty(parsed.Arguments))
                return false;

            if (!Path.GetFileName(parsed.FileName).Equals(UpdateExeFileName, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!parsed.Arguments.Contains(UninstallArgument, StringComparison.OrdinalIgnoreCase))
                return false;

            return IsInsideLocalAppData(parsed.FileName);
        }

        public static bool IsInsideLocalAppData(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;

            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return !string.IsNullOrEmpty(localAppData) &&
                   PathTools.SubPathIsInsideBasePath(localAppData, path, true, false);
        }

        /// <summary>
        /// Find a Squirrel application root directory starting from the given path and walking up to 3 levels.
        /// Returns null if no Squirrel directory is found.
        /// </summary>
        /// <param name="path">Directory or file path inside the Squirrel application directory.</param>
        /// <param name="requireUpdateExeAndMarker">
        /// When true, the directory must contain Update.exe and at least one Squirrel marker.
        /// When false, a surviving Update.exe or a surviving marker is enough (used for leftover detection after uninstall).
        /// </param>
        public static string FindSquirrelRoot(string path, bool requireUpdateExeAndMarker = true)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            try
            {
                var directory = new DirectoryInfo(path);
                for (var i = 0; i < 3 && directory != null; i++, directory = directory.Parent)
                {
                    if (IsSquirrelRootDirectory(directory, requireUpdateExeAndMarker))
                        return directory.FullName;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or SecurityException or UnauthorizedAccessException)
            {
            }

            return null;
        }

        public static bool IsSquirrelRootDirectory(DirectoryInfo directory, bool requireUpdateExeAndMarker = true)
        {
            if (directory == null)
                return false;

            try
            {
                if (!directory.Exists)
                    return false;

                var hasUpdateExe = File.Exists(Path.Combine(directory.FullName, UpdateExeFileName));
                var hasMarker = HasSquirrelMarker(directory);

                return requireUpdateExeAndMarker ? hasUpdateExe && hasMarker : hasUpdateExe || hasMarker;
            }
            catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool HasSquirrelMarker(DirectoryInfo directory)
        {
            var fullName = directory.FullName;

            if (File.Exists(Path.Combine(fullName, SquirrelSetupLogName)) ||
                File.Exists(Path.Combine(fullName, SquirrelShortcutLogName)))
                return true;

            if (Directory.Exists(Path.Combine(fullName, PackagesDirectoryName)))
                return true;

            return directory.EnumerateDirectories(AppDirectoryPattern).Any();
        }

        /// <summary>
        /// Resolve the Squirrel application root directory to suggest as junk after uninstall.
        /// Works even when Update.exe was already removed and only packages or log files survived.
        /// </summary>
        public static string FindSquirrelRootForJunk(ApplicationUninstallerEntry target)
        {
            if (target == null)
                return null;

            if (!string.IsNullOrEmpty(target.UninstallerFullFilename))
            {
                try
                {
                    var uninstallerDirectory = Path.GetDirectoryName(target.UninstallerFullFilename);
                    if (!string.IsNullOrEmpty(uninstallerDirectory))
                    {
                        var directory = new DirectoryInfo(uninstallerDirectory);
                        if (IsSquirrelRootDirectory(directory, false))
                            return directory.FullName;
                    }
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or SecurityException or UnauthorizedAccessException)
                {
                }
            }

            return FindSquirrelRoot(target.InstallLocation, false);
        }
    }
}
