using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using AvaloniaBitmap = Avalonia.Media.Imaging.Bitmap;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>
    ///     Avalonia replacement for UninstallTools.Controls.UninstallerIconGetter. Extracts application icons once and
    ///     keeps the same fallback rules (invalid, MSI, update/windows feature, parent icon).
    /// </summary>
    public static class IconService
    {
        private static readonly object Sync = new();
        private static readonly Dictionary<string, AvaloniaBitmap?> Cache = new(StringComparer.Ordinal);

        private static AvaloniaBitmap? _application;
        private static AvaloniaBitmap? _invalid;
        private static AvaloniaBitmap? _windows;
        private static AvaloniaBitmap? _update;
        private static AvaloniaBitmap? _msiexec;
        private static bool _initialized;

        private static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            _application = FromIcon(SystemIcons.Application);
            _invalid = FromIcon(SystemIcons.Exclamation);
            _windows = FromIcon(SystemIcons.Shield);
            _update = _windows;
            try
            {
                var windowsPath = Environment.GetFolderPath(Environment.SpecialFolder.System);
                var msi = System.Drawing.Icon.ExtractAssociatedIcon(Path.Combine(windowsPath, "msiexec.exe"));
                _msiexec = msi != null ? FromIcon(msi) : _application;
            }
            catch
            {
                _msiexec = _application;
            }
        }

        public static AvaloniaBitmap? FromIcon(Icon icon)
        {
            try
            {
                using var bitmap = icon.ToBitmap();
                using var ms = new MemoryStream();
                bitmap.Save(ms, ImageFormat.Png);
                ms.Position = 0;
                return new AvaloniaBitmap(ms);
            }
            catch
            {
                return null;
            }
        }

        public static AvaloniaBitmap? FromBitmap(System.Drawing.Bitmap? bitmap)
        {
            if (bitmap == null) return null;
            try
            {
                using var ms = new MemoryStream();
                bitmap.Save(ms, ImageFormat.Png);
                ms.Position = 0;
                return new AvaloniaBitmap(ms);
            }
            catch
            {
                return null;
            }
        }

        public static void UpdateIconList(IEnumerable<ApplicationUninstallerEntry> entries)
        {
            lock (Sync)
            {
                EnsureInitialized();
                foreach (var obj in entries)
                {
                    if (string.IsNullOrEmpty(obj.DisplayName) || Cache.ContainsKey(obj.DisplayName))
                        continue;
                    try
                    {
                        var image = obj.GetIcon();
                        if (image != null)
                            Cache[obj.DisplayName] = FromIcon(image);
                    }
                    catch
                    {
                        // ignored, fallback icon will be used
                    }
                }
            }
        }

        public static AvaloniaBitmap? GetIconFallback()
        {
            lock (Sync)
            {
                EnsureInitialized();
                return _application;
            }
        }

        public static AvaloniaBitmap? GetIcon(ApplicationUninstallerEntry entry)
        {
            if (entry == null) return null;
            lock (Sync)
            {
                EnsureInitialized();

                if (!string.IsNullOrEmpty(entry.DisplayName) && Cache.TryGetValue(entry.DisplayName, out var cached) && cached != null)
                    return cached;

                if (!string.IsNullOrEmpty(entry.ParentKeyName))
                {
                    if (entry.ParentKeyName.Equals("OperatingSystem"))
                        return _windows;
                    if (Cache.TryGetValue(entry.ParentKeyName, out var parentIcon) && parentIcon != null)
                        return parentIcon;
                }

                if (entry.IsUpdate || entry.UninstallerKind == UninstallerType.WindowsFeature)
                    return _update;
                if (entry.UninstallerKind == UninstallerType.Msiexec || entry.UninstallerKind == UninstallerType.SdbInst)
                    return _msiexec;
                if (entry.IsValid)
                    return _application;
                return _invalid;
            }
        }
    }
}
