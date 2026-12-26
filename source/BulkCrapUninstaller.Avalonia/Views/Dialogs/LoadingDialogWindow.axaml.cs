using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    /// <summary>
    ///     Controller handed to background work started by <see cref="LoadingDialog.ShowDialogAsync" />.
    ///     Thread-safe; UI updates are marshalled to the UI thread.
    /// </summary>
    public sealed class LoadingController
    {
        private readonly LoadingDialogWindow _window;
        private volatile bool _abort;

        internal LoadingController(LoadingDialogWindow window)
        {
            _window = window;
        }

        public bool Abort => _abort;

        internal void RequestAbort()
        {
            _abort = true;
        }

        public void SetTitle(string newTitle)
        {
            Dispatcher.UIThread.Post(() => _window.SetTitle(newTitle));
        }

        public void SetMaximum(int value)
        {
            Dispatcher.UIThread.Post(() => _window.SetMainMaximum(value));
        }

        public void SetProgress(int value, string? description = null, bool forceNoAnimation = false)
        {
            Dispatcher.UIThread.Post(() => _window.SetMainProgress(value, description));
        }

        public void SetSubMaximum(int value)
        {
            Dispatcher.UIThread.Post(() => _window.SetSubMaximum(value));
        }

        public void SetSubProgress(int value, string? description = null, bool forceNoAnimation = false)
        {
            Dispatcher.UIThread.Post(() => _window.SetSubProgress(value, description));
        }

        public void SetSubProgressVisible(bool visible)
        {
            Dispatcher.UIThread.Post(() => _window.SetSubProgressVisible(visible));
        }

        public void CloseDialog()
        {
            Dispatcher.UIThread.Post(() => _window.Close());
        }
    }

    /// <summary>
    ///     Avalonia port of Klocman.Forms.LoadingDialog: shows a small progress window while work runs on a background
    ///     thread, with optional cooperative cancellation through <see cref="LoadingController.Abort" />.
    /// </summary>
    public partial class LoadingDialogWindow : Window
    {
        private readonly bool _allowCancel;
        private bool _workFinished;

        public LoadingDialogWindow() : this("Working...", true)
        {
        }

        public LoadingDialogWindow(string title, bool allowCancel)
        {
            InitializeComponent();
            Title = "Bulk Crap Uninstaller";
            _allowCancel = allowCancel;
            CancelButton.IsVisible = allowCancel;
            if (!string.IsNullOrEmpty(title))
                StatusLabel.Text = title;
        }

        public LoadingController? Controller { get; internal set; }

        internal void SetTitle(string title)
        {
            if (!string.IsNullOrEmpty(title))
                Title = title;
        }

        internal void SetMainMaximum(int value)
        {
            if (value < 0)
            {
                MainProgress.IsIndeterminate = true;
                return;
            }

            MainProgress.IsIndeterminate = false;
            MainProgress.Maximum = Math.Max(1, value);
        }

        internal void SetMainProgress(int value, string? description)
        {
            if (!string.IsNullOrEmpty(description))
                StatusLabel.Text = description;
            if (MainProgress.IsIndeterminate) return;
            if (value < 0)
            {
                MainProgress.IsIndeterminate = true;
                return;
            }

            MainProgress.Value = Math.Max(0, Math.Min(MainProgress.Maximum, value));
        }

        internal void SetSubMaximum(int value)
        {
            if (value < 0)
            {
                SubProgress.IsIndeterminate = true;
                return;
            }

            SubProgress.IsIndeterminate = false;
            SubProgress.Maximum = Math.Max(1, value);
        }

        internal void SetSubProgress(int value, string? description)
        {
            if (description != null)
                SubStatusLabel.Text = description;
            if (SubProgress.IsIndeterminate) return;
            if (value < 0)
            {
                SubProgress.IsIndeterminate = true;
                return;
            }

            SubProgress.Value = Math.Max(0, Math.Min(SubProgress.Maximum, value));
        }

        internal void SetSubProgressVisible(bool visible)
        {
            SubProgress.IsVisible = visible;
            SubStatusLabel.IsVisible = visible;
        }

        internal void MarkWorkFinished()
        {
            _workFinished = true;
        }

        protected override void OnClosed(EventArgs e)
        {
            // Stop the indeterminate progress animations explicitly so no animation clock survives the closed dialog.
            MainProgress.IsIndeterminate = false;
            SubProgress.IsIndeterminate = false;
            base.OnClosed(e);
        }

        private void OnCancelClick(object? sender, RoutedEventArgs e)
        {
            RequestCancel();
        }

        private void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                RequestCancel();
                e.Handled = true;
            }
        }

        private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
        {
            if (!_workFinished && _allowCancel)
            {
                // Closing the window requests cancellation; the worker closes the dialog when it actually stops.
                RequestCancel();
                e.Cancel = true;
            }
        }

        private void RequestCancel()
        {
            if (!_allowCancel || _workFinished) return;
            Controller?.RequestAbort();
            CancelButton.IsEnabled = false;
            HintLabel.Text = "Cancelling...";
        }
    }

    public static class LoadingDialog
    {
        /// <summary>
        ///     Runs <paramref name="work" /> on a background thread while showing the loading dialog.
        ///     Returns the exception thrown by the work (null on success). OperationCanceledException means the user
        ///     cancelled the operation.
        /// </summary>
        public static async Task<Exception?> ShowDialogAsync(Window? owner, string title, Action<LoadingController> work,
            bool allowCancel = true)
        {
            var dialog = new LoadingDialogWindow(title, allowCancel);
            var controller = new LoadingController(dialog);
            dialog.Controller = controller;

            Exception? error = null;
            var workTask = Task.Run(() =>
            {
                try
                {
                    work(controller);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        dialog.MarkWorkFinished();
                        dialog.Close();
                    });
                }
            });

            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await dialog.ShowDialog(owner);
            }
            else
            {
                dialog.Show();
                // Wait until closed; the work task closes it when finished.
                if (!dialog.IsVisible) await Task.Yield();
                while (dialog.IsVisible)
                    await Task.Delay(25);
            }

            await workTask;
            return error;
        }
    }
}
