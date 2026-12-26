using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman.Extensions;
using Klocman.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    /// <summary>
    ///     Avalonia port of Forms.Helpers.TargetWindow + Controls.FileTargeter + Klocman Subsystems.WindowTargeter.
    ///     Lets the user pick an application by its window, by a shortcut/executable, or by its install directory.
    /// </summary>
    public partial class TargetWindow : Window
    {
        private Action<bool>? _setMainWindowVisible;
        private ICollection<DirectoryInfo>? _result;
        private bool _picking;

        public TargetWindow()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();
        }

        public static async Task<ICollection<DirectoryInfo>?> ShowDialogAsync(Window? owner, Action<bool> setMainWindowVisible)
        {
            var window = new TargetWindow { _setMainWindowVisible = setMainWindowVisible };
            var tcs = new TaskCompletionSource<bool>();
            window.Closed += (_, _) =>
            {
                if (owner != null) owner.IsEnabled = true;
                tcs.TrySetResult(true);
            };
            if (owner != null && owner.IsVisible)
            {
                // Owned window instead of a modal dialog so it can be hidden while picking a window under the cursor.
                owner.IsEnabled = false;
                window.Show(owner);
                window.Activate();
            }
            else
            {
                window.Show();
            }

            await tcs.Task;
            return window._result;
        }

        private void Finish(ICollection<DirectoryInfo> directories)
        {
            _result = directories;
            Close();
        }

        private static async Task ReportNoFilesAsync(Window owner)
        {
            await MessageBoxes.InfoAsync("No files were selected",
                "Target window",
                "No files or directories were selected. Select a file, shortcut or directory that belongs to the application.",
                MsgIcon.Warning, owner);
        }

        // ---------------------------------------------------------------------
        // File / folder targeting
        // ---------------------------------------------------------------------

        private async void OnPickFileClick(object? sender, RoutedEventArgs e)
        {
            var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storage == null) return;
            try
            {
                var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Select a shortcut or application file",
                    AllowMultiple = true,
                    FileTypeFilter = new[] { FilePickerFileTypes.All }
                });
                var paths = files.Select(x => x.TryGetLocalPath()).Where(x => !string.IsNullOrEmpty(x)).Cast<string>().ToList();
                if (paths.Count == 0)
                {
                    await ReportNoFilesAsync(this);
                    return;
                }

                await ProcessFilesAsync(paths);
            }
            catch (Exception ex)
            {
                await MessageBoxes.GenericErrorAsync(this, ex);
            }
        }

        private async void OnPickFolderClick(object? sender, RoutedEventArgs e)
        {
            var path = await MessageBoxes.SelectFolderAsync("Select the install directory of the application", this);
            if (string.IsNullOrEmpty(path))
            {
                await ReportNoFilesAsync(this);
                return;
            }

            await ProcessFilesAsync(new[] { path });
        }

        private async Task ProcessFilesAsync(ICollection<string> files)
        {
            if (files == null || files.Count < 1)
            {
                await ReportNoFilesAsync(this);
                return;
            }

            var folders = new List<string>();
            foreach (var file in files)
            {
                var fname = file;
                if (string.IsNullOrEmpty(fname))
                    continue;

                var rewind = true;
                while (rewind)
                {
                    rewind = false;
                    if (Directory.Exists(fname))
                    {
                        folders.Add(fname);
                        continue;
                    }

                    if (!File.Exists(fname))
                    {
                        try
                        {
                            fname = ProcessTools.SeparateArgsFromCommand(file).FileName;
                            if (Directory.Exists(fname))
                            {
                                folders.Add(fname);
                                continue;
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine(ex);
                        }
                    }

                    if (fname.TrimEnd().EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            var result = WindowsTools.ResolveShortcut(fname);
                            if (result != null)
                            {
                                fname = result;
                                rewind = true;
                            }
                        }
                        catch (Exception ex)
                        {
                            await MessageBoxes.GenericErrorAsync(this, ex);
                        }
                    }
                    else
                    {
                        try
                        {
                            var dirName = Path.GetDirectoryName(fname);
                            if (!string.IsNullOrEmpty(dirName))
                                folders.Add(dirName);
                        }
                        catch (Exception ex)
                        {
                            await MessageBoxes.GenericErrorAsync(this, ex);
                        }
                    }
                }
            }

            var distinctFolders = folders.Where(x => x != null)
                .Select(x => x.SafeNormalize().ToLowerInvariant().Trim().Trim('\'', '"').Trim())
                .Distinct();
            var folderInfos = distinctFolders.Select(x =>
            {
                try
                {
                    return new DirectoryInfo(x);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex);
                    return null;
                }
            }).Where(x => x != null).Cast<DirectoryInfo>();
            var results = folderInfos.Where(x => !UninstallToolsGlobalConfig.IsSystemDirectory(x) && !UninstallToolsGlobalConfig.IsKnownFolder(x)).ToList();

            if (results.Count == 0)
            {
                await ReportNoFilesAsync(this);
                return;
            }

            Finish(results);
        }

        // ---------------------------------------------------------------------
        // Window targeting
        // ---------------------------------------------------------------------

        private async void OnPickWindowClick(object? sender, RoutedEventArgs e)
        {
            if (_picking) return;
            _picking = true;
            PickWindowButton.IsEnabled = false;
            PickStatusText.Text = "Picking a window...";
            Hide();
            _setMainWindowVisible?.Invoke(false);

            try
            {
                // Wait for the mouse button to be released first so the click on the button itself is not counted.
                while (IsKeyDown(VK_LBUTTON))
                    await Task.Delay(30);

                var deadline = DateTime.UtcNow.AddMinutes(5);
                while (DateTime.UtcNow < deadline)
                {
                    await Task.Delay(40);
                    if (IsKeyDown(VK_RBUTTON) || IsKeyDown(VK_ESCAPE))
                    {
                        PickStatusText.Text = "Picking cancelled.";
                        return;
                    }

                    if (!IsKeyDown(VK_LBUTTON)) continue;

                    if (!GetCursorPos(out var pt)) continue;
                    var hwnd = WindowFromPoint(pt);
                    if (hwnd == IntPtr.Zero) continue;
                    GetWindowThreadProcessId(hwnd, out var processId);
                    if (processId == 0 || processId == (uint)Environment.ProcessId) continue;

                    try
                    {
                        using var process = Process.GetProcessById((int)processId);
                        var fileName = process.MainModule?.FileName;
                        if (string.IsNullOrEmpty(fileName)) continue;
                        if (PathTools.SubPathIsInsideBasePath(Program.AssemblyLocation.FullName, fileName, true, true))
                            continue;
                        var parentDirectory = new FileInfo(fileName).Directory;
                        if (parentDirectory == null) continue;

                        PickStatusText.Text = string.Empty;
                        Finish(new List<DirectoryInfo> { parentDirectory });
                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex);
                    }
                }
            }
            finally
            {
                _picking = false;
                PickWindowButton.IsEnabled = true;
                if (IsVisible == false && _result == null)
                {
                    Show();
                }

                _setMainWindowVisible?.Invoke(true);
            }
        }

        private void OnCancelClick(object? sender, RoutedEventArgs e)
        {
            _result = null;
            Close();
        }

        private const int VK_LBUTTON = 0x01;
        private const int VK_RBUTTON = 0x02;
        private const int VK_ESCAPE = 0x1B;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private static bool IsKeyDown(int vKey) => (GetAsyncKeyState(vKey) & 0x8000) != 0;

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    }
}
