using System;
using System.Threading.Tasks;
using Avalonia.Controls;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    /// <summary>Avalonia port of Klocman.Forms.ProcessWaiter (dialog mode).</summary>
    public partial class ProcessWaiterWindow : Window
    {
        private bool _result;

        public ProcessWaiterWindow() : this(Array.Empty<int>(), false)
        {
        }

        public ProcessWaiterWindow(int[] processIds, bool processChildren)
        {
            InitializeComponent();
            Icon = Core.AppInfo.LoadWindowIcon();
            Waiter.Initialize(processIds, processChildren);
            Waiter.AllProcessesClosed += (_, _) =>
            {
                _result = true;
                Close();
            };
            Waiter.CancelClicked += (_, _) =>
            {
                _result = false;
                Close();
            };
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            Waiter.StartUpdating();
            if (!Waiter.ProcessesStillRunning)
            {
                _result = true;
                Close();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            Waiter.StopUpdating();
            base.OnClosed(e);
        }

        /// <summary>Returns true when all processes were closed (or none were running), false when cancelled.</summary>
        public static async Task<bool> ShowDialogAsync(Window? owner, int[] processIds, bool processChildren)
        {
            if (processIds == null || processIds.Length == 0) return true;
            var window = new ProcessWaiterWindow(processIds, processChildren);
            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await window.ShowDialog(owner);
            }
            else
            {
                var tcs = new TaskCompletionSource<bool>();
                window.Closed += (_, _) => tcs.TrySetResult(window._result);
                window.Show();
                await tcs.Task;
            }

            return window._result;
        }
    }
}
