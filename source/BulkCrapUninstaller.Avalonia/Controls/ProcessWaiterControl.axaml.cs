using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Bitmap = Avalonia.Media.Imaging.Bitmap;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using Klocman.Tools;

namespace BulkCrapUninstaller.Avalonia.Controls
{
    /// <summary>
    ///     Avalonia port of Klocman.Forms.ProcessWaiterControl: lists processes that could block an uninstall, lets the
    ///     user kill them individually or all at once, ignore them, or cancel, and closes once they all exited.
    /// </summary>
    public partial class ProcessWaiterControl : UserControl
    {
        public sealed class ProcessItem
        {
            public ProcessItem(int id, string name, Bitmap? icon)
            {
                Id = id;
                Name = name;
                Icon = icon;
            }

            public int Id { get; }
            public string Name { get; }
            public Bitmap? Icon { get; }
            public string IdText => "PID " + Id;
        }

        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(600) };
        private readonly ObservableCollection<ProcessItem> _items = new();
        private readonly Dictionary<int, Process> _processes = new();
        private readonly Dictionary<int, int> _childToParent = new();
        private bool _processChildren;
        private bool _updating;

        public ProcessWaiterControl()
        {
            InitializeComponent();
            ProcessList.ItemsSource = _items;
            _timer.Tick += (_, _) => UpdateProcesses();
        }

        public event EventHandler? AllProcessesClosed;
        public event EventHandler? CancelClicked;
        public event EventHandler? IgnoreClicked;

        public bool ProcessesStillRunning => _items.Count > 0;

        public bool ShowIgnoreAndCancel
        {
            get => IgnoreButton.IsVisible;
            set
            {
                IgnoreButton.IsVisible = value;
                IgnoreButton.IsEnabled = value;
                CancelButton.IsVisible = value;
                CancelButton.IsEnabled = value;
            }
        }

        public void Initialize(int[] processIds, bool processChildren)
        {
            _processChildren = processChildren;
            _processes.Clear();
            _childToParent.Clear();
            _items.Clear();

            foreach (var id in processIds)
            {
                try
                {
                    var process = Process.GetProcessById(id);
                    if (process.HasExited) continue;
                    _processes[id] = process;
                    _items.Add(CreateItem(process));
                    if (!processChildren) continue;
                    try
                    {
                        foreach (var childId in ProcessTools.GetChildProcesses(id))
                        {
                            try
                            {
                                var child = Process.GetProcessById(childId);
                                if (child.HasExited) continue;
                                _processes[childId] = child;
                                _childToParent[childId] = id;
                                _items.Add(CreateItem(child, isChild: true));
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
                catch (Exception ex)
                {
                    Console.WriteLine(ex);
                }
            }

            KillButton.IsEnabled = false;
            KillAllButton.IsEnabled = _items.Count > 0;
        }

        private static ProcessItem CreateItem(Process process, bool isChild = false)
        {
            var name = string.IsNullOrEmpty(process.MainWindowTitle) ? process.ProcessName : process.MainWindowTitle;
            if (isChild) name = "    ↳ " + name;
            Bitmap? icon = null;
            try
            {
                var path = process.MainModule?.FileName;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    var ico = System.Drawing.Icon.ExtractAssociatedIcon(path);
                    if (ico != null) icon = IconService.FromIcon(ico);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }

            if (icon == null) icon = IconService.GetIconFallback();
            return new ProcessItem(process.Id, name, icon);
        }

        public void StartUpdating()
        {
            if (_items.Count == 0)
                return;
            _updating = true;
            _timer.Start();
        }

        public void StopUpdating()
        {
            _updating = false;
            _timer.Stop();
        }

        private void UpdateProcesses()
        {
            if (!_updating) return;

            var exited = new List<int>();
            foreach (var pair in _processes)
            {
                try
                {
                    if (pair.Value.HasExited)
                        exited.Add(pair.Key);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex);
                    exited.Add(pair.Key);
                }
            }

            foreach (var id in exited)
            {
                _processes.Remove(id);
                _childToParent.Remove(id);
                var item = _items.FirstOrDefault(x => x.Id == id);
                if (item != null) _items.Remove(item);
            }

            KillAllButton.IsEnabled = _items.Count > 0;

            if (_items.Count == 0)
            {
                _timer.Stop();
                _updating = false;
                AllProcessesClosed?.Invoke(this, EventArgs.Empty);
            }
        }

        private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            KillButton.IsEnabled = ProcessList.SelectedItem is ProcessItem;
        }

        private void OnKillClick(object? sender, RoutedEventArgs e)
        {
            if (ProcessList.SelectedItem is not ProcessItem item) return;
            try
            {
                if (_processes.TryGetValue(item.Id, out var process))
                    process.Kill();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        private async void OnKillAllClick(object? sender, RoutedEventArgs e)
        {
            var owner = TopLevel.GetTopLevel(this) as Window;
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings("Kill all processes", "Are you sure you want to kill all listed processes?",
                    "Any unsaved data opened in those applications will be lost.", MsgIcon.Warning,
                    "Kill all", "Cancel"));
            if (result != PressedButton.Middle) return;

            foreach (var process in _processes.Values.ToList())
            {
                try
                {
                    process.Kill();
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex);
                }
            }

            UpdateProcesses();
        }

        private void OnIgnoreClick(object? sender, RoutedEventArgs e)
        {
            IgnoreClicked?.Invoke(this, EventArgs.Empty);
        }

        private void OnCancelClick(object? sender, RoutedEventArgs e)
        {
            CancelClicked?.Invoke(this, EventArgs.Empty);
        }
    }
}
