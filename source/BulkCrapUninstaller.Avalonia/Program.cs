/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Xml.Linq;
using Avalonia;
using BulkCrapUninstaller.Avalonia;
using BulkCrapUninstaller.Avalonia.Views;
using BulkCrapUninstaller.Functions.Ratings;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.IO;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstaller
{
    /// <summary>
    ///     Shared application state and startup logic. Kept compatible with the original frontend so non-UI code
    ///     (ratings, updates, usage tracking, ...) can be reused unchanged.
    /// </summary>
    public static class Program
    {
        private static DirectoryInfo _assemblyLocation;
        private static string _installedRegistryKeyName;
        private static bool? _isInstalled;

        public static DirectoryInfo AssemblyLocation
        {
            get
            {
                if (_assemblyLocation == null)
                {
                    var location = Assembly.GetAssembly(typeof(Program))?.Location;
                    if (location == null) throw new InvalidOperationException("Failed to get entry assembly location");
                    if (Path.HasExtension(location))
                        location = PathTools.GetDirectory(location);
                    _assemblyLocation = new DirectoryInfo(location);
                }
                return _assemblyLocation;
            }
        }

        public static Version AssemblyVersion => Assembly.GetExecutingAssembly().GetName().Version;

        /// <summary>
        ///     Do not call before CheckForOldSettings() completes
        /// </summary>
        public static bool EnableDebug => Debugger.IsAttached || Settings.Default.Debug;

        /// <summary>
        /// Don't use settings
        /// </summary>
        public static Uri ConnectionString { get; } = Debugger.IsAttached ? new Uri(@"http://localhost:7721") : new Uri(@"http://bugsklocman.ddns.net:7721");

        public static string InstalledRegistryKeyName
        {
            get
            {
                if (_installedRegistryKeyName == null)
                    GetInstalledRegKey();
                return _installedRegistryKeyName;
            }
        }

        public static bool IsAfterUpgrade { get; private set; }

        /// <summary>
        ///     Use setter to override the value
        /// </summary>
        public static bool IsInstalled
        {
            get
            {
                if (!_isInstalled.HasValue)
                    _isInstalled = InstalledRegistryKeyName.IsNotEmpty();
                return _isInstalled.Value;
            }
            internal set { _isInstalled = value; }
        }

        internal static string ConfigFileFullname { get; private set; }

        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                NBugConfigurator.SetupNBug();
            }
            catch (Exception ex)
            {
                Console.WriteLine(@"Failed to set up crash reporting: " + ex);
            }

            using (LogWriter.StartLogging())
            {
                try
                {
                    Directory.SetCurrentDirectory(AssemblyLocation.FullName);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex);
                }

                try
                {
                    _mutex = new Mutex(true, MUTEX_NAME, out var createdNew);
                    if (!createdNew)
                    {
                        _mutex.Dispose();
                        HandleBeingSecondInstance();
                        return;
                    }

                    SetupDependencies();

                    BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
                }
                finally
                {
                    ProcessShutdown();
                }
            }
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();
        }

        private const string MUTEX_NAME = @"Global\BCU-singleinstance";
        private static Mutex _mutex;

        public static bool IsRestarting { get; internal set; }

        private static void ProcessShutdown()
        {
            try
            {
                if (!IsRestarting && _mutex != null && !_mutex.SafeWaitHandle.IsClosed)
                    _mutex.ReleaseMutex();
                _mutex?.Dispose();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            // If running as portable, delete any leftovers from the system
            if (!IsRestarting && !IsInstalled && !EnableDebug)
                StartLogCleaner();
        }

        /// <summary>
        ///     Restart the application (used after changing the language or resetting settings).
        /// </summary>
        public static void Restart()
        {
            try
            {
                IsRestarting = true;
                _mutex?.ReleaseMutex();
                _mutex?.Dispose();
                _mutex = null;

                var processPath = Environment.ProcessPath;
                var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
                if (!string.IsNullOrEmpty(processPath) &&
                    Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                {
                    // Started through "dotnet BCUninstaller.dll"
                    var dll = Assembly.GetEntryAssembly()?.Location;
                    if (!string.IsNullOrEmpty(dll))
                        Process.Start(new ProcessStartInfo(processPath) { UseShellExecute = true, Arguments = "\"" + dll + "\" " + string.Join(" ", args.Select(a => "\"" + a + "\"")) });
                }
                else if (!string.IsNullOrEmpty(processPath))
                {
                    Process.Start(new ProcessStartInfo(processPath) { UseShellExecute = true, Arguments = string.Join(" ", args.Select(a => "\"" + a + "\"")) });
                }

                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                IsRestarting = false;
                Console.WriteLine(@"Failed to restart: " + ex);
            }
        }

        private static void HandleBeingSecondInstance()
        {
            try
            {
                var location = Assembly.GetAssembly(typeof(Program))!.Location;
                if (location.EndsWith(".dll")) location = location.Substring(0, location.Length - 3) + "exe";
                var otherBcu = Process.GetProcesses().FirstOrDefault(x =>
                {
                    try
                    {
                        return string.Equals(x.MainModule!.FileName, location, StringComparison.OrdinalIgnoreCase);
                    }
                    catch
                    {
                        return false;
                    }
                });

                var mainWind = otherBcu?.MainWindowHandle;
                if (mainWind != null && mainWind != IntPtr.Zero)
                {
                    try
                    {
                        NativeMethods.SetForegroundWindow(otherBcu.MainWindowHandle.ToInt32());
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        private static class NativeMethods
        {
            [DllImport("user32.dll")]
            public static extern int SetForegroundWindow(int hwnd);
        }

        private static void SetupDependencies()
        {
            // Order is semi-important, prepare settings should go first.
            PrepareSettings();
            CultureConfigurator.SetupCulture();
        }

        /// <summary>
        ///     Remove old or invalid setting files and make sure settings are ready to be used.
        ///     Run before the settings are used, best at the very start of the application.
        /// </summary>
        internal static void PrepareSettings()
        {
            const string exeName = "BCUninstaller";
            IsAfterUpgrade = false;
            try
            {
                var dir = AssemblyLocation;

                // Check if we are bundled with a launcher and place settings in the same folder as the launcher, so they are shared between different builds
                if (dir.Name.StartsWith("win-") && dir.Parent != null &&
                    File.Exists(Path.Combine(dir.Parent.FullName, exeName + ".exe"))) dir = dir.Parent;

                var settingsDir = dir.FullName;
                ConfigFileFullname = Path.Combine(settingsDir, exeName + ".settings");
                PortableSettingsProvider.PortableSettingsProvider.AppSettingsPathOverride = settingsDir;
                PortableSettingsProvider.PortableSettingsProvider.ApplicationNameOverride = exeName;

                var settingsXmlDocument = XDocument.Parse(File.ReadAllText(ConfigFileFullname));
                if (settingsXmlDocument.Root == null) throw new FormatException("Missing root element");

                var result = settingsXmlDocument.Root.Element("MiscVersion");
                if (result == null) throw new FormatException("Invalid version number");
                if (result.Value.Equals("Reset")) throw new OperationCanceledException("Settings reset was requested");
                if (!string.IsNullOrWhiteSpace(result.Value) && new Version(result.Value) < AssemblyVersion)
                    IsAfterUpgrade = true;

                // One extra check to make sure loading and using the settings doesn't throw
                Settings.Default.Reload();
                Settings.Default.AdvancedSimulate = Settings.Default.AdvancedSimulate;
            }
            catch (Exception ex)
            {
                if (ex is FileNotFoundException)
                    Console.WriteLine(@"Settings file not found, creating new one.");
                else if (ex is not OperationCanceledException)
                    Console.WriteLine(@"Failed to load settings from the config file: " + ex);

                try { File.Delete(ConfigFileFullname); } catch { /* ignore */ }
                Settings.Default.Reload();
            }

            // Ensure the user ID is valid
            if (Settings.Default.MiscUserId == 0)
                Settings.Default.MiscUserId = GetUniqueUserId();
            if (IsAfterUpgrade)
                ClearCaches(false);
        }

        /// <summary>
        /// Get an ID that is unlikely to be duplicate but that should always return the same on current pc
        /// </summary>
        private static ulong GetUniqueUserId()
        {
            var windowsIdentity = WindowsIdentity.GetCurrent();
            string networkIdentity;
            try
            {
                var networkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
                networkIdentity = string.Join("", networkInterfaces.Select(x => x.GetPhysicalAddress().ToString()));
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                networkIdentity = e.ToString();
            }

            var idStr = windowsIdentity.User?.Value + string.Join("", windowsIdentity.Claims.Select(x => x.Value)) + networkIdentity;
            return UninstallerRatingManager.Utils.StableHash(idStr);
        }

        /// <summary>
        /// Check if this application is installed by looking for the registry key created by the installer.
        /// If the key is not found it means this is most likely a portable version.
        /// </summary>
        private static void GetInstalledRegKey()
        {
            // This GUID is the AppID from the installer. It can end with an optional identifier if the installer had to create a new key because of a conflict.
            const string appId = "f4fef76c-1aa9-441c-af7e-d27f58d898d1";
            const string regUninstallersKeyDirect = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            try
            {
                using var regKey = Registry.LocalMachine.OpenSubKey(regUninstallersKeyDirect);
                if (regKey == null)
                    throw new ArgumentException("Could not open Software registry key");
                var keyNames = regKey.GetSubKeyNames().Where(x => x.Contains(appId, StringComparison.InvariantCultureIgnoreCase));
                foreach (var keyName in keyNames)
                {
                    using var subKey = regKey.OpenSubKey(keyName, true);
                    var installLocation = subKey?.GetStringSafe(RegistryFactory.RegistryNameInstallLocation);
                    if (string.IsNullOrEmpty(installLocation)) continue;
                    if (PathTools.SubPathIsInsideBasePath(installLocation, AssemblyLocation.FullName, true, true))
                    {
                        // We are installed!
                        _installedRegistryKeyName = keyName;
                        // Update the version number in case it changed, so the user can see it in the list of installed programs
                        subKey.SetValue("DisplayVersion", AssemblyVersion.ToString(), RegistryValueKind.String);
                    }
                }
            }
            catch
            {
                _installedRegistryKeyName = String.Empty;
            }
        }

        public static void StartLogCleaner()
        {
            try
            {
                const string cleanerName = "CleanLogs.bat";
                var cleanerPath = Path.Combine(AssemblyLocation.FullName, cleanerName);
                if (!File.Exists(cleanerPath))
                {
                    Console.WriteLine(@"WARNING: CleanLogs.bat doesn't exist, can't clean logs.");
                    return;
                }

                // Run cleanup script in minimized cmd window
                var ps = new ProcessStartInfo
                {
                    WorkingDirectory = AssemblyLocation.FullName,
                    FileName = "cmd.exe",
                    Arguments = "/c start /min " + cleanerName,
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Minimized
                };
                Process.Start(ps);
            }
            catch (Exception ex)
            {
                // Ignore errors, not critical
                Console.WriteLine(ex);
            }
        }

        public static void ClearCaches(bool showErrors)
        {
            try
            {
                MainWindow.CertificateCache.ClearChache();
                UninstallToolsGlobalConfig.ClearChache();
            }
            catch (SystemException systemException)
            {
                if (showErrors)
                    Console.WriteLine(@"Failed to clear caches: " + systemException);
                else
                    Console.WriteLine(systemException);
            }
        }

        public static HttpClient HomeServerClient
        {
            get
            {
                var cl = new HttpClient();
                cl.BaseAddress = ConnectionString;
                return cl;
            }
        }
    }
}
