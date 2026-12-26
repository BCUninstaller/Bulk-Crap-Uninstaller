using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    /// <summary>Fluent replacement for Klocman.Forms.StringEditBox / CustomNoteDialog.</summary>
    public partial class TextInputDialog : Window
    {
        private bool _accepted;

        public TextInputDialog()
        {
            InitializeComponent();
        }

        public string InputText
        {
            get => InputBox.Text ?? string.Empty;
            set => InputBox.Text = value;
        }

        public static async Task<string?> ShowAsync(Window? owner, string title, string description, string initialText,
            string okText = "OK", string cancelText = "Cancel", bool multiline = false, bool selectAll = false)
        {
            var dialog = new TextInputDialog();
            dialog.Title = title;
            dialog.DescriptionText.Text = description;
            dialog.DescriptionText.IsVisible = !string.IsNullOrEmpty(description);
            dialog.InputText = initialText ?? string.Empty;
            dialog.OkButton.Content = okText;
            dialog.CancelButton.Content = cancelText;
            if (multiline)
            {
                dialog.InputBox.AcceptsReturn = true;
                dialog.InputBox.MinHeight = 150;
            }

            dialog.Opened += (_, _) =>
            {
                dialog.InputBox.Focus();
                if (selectAll) dialog.InputBox.SelectAll();
                else dialog.InputBox.CaretIndex = dialog.InputBox.Text?.Length ?? 0;
            };

            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await dialog.ShowDialog(owner);
            }
            else
            {
                var tcs = new TaskCompletionSource<bool>();
                dialog.Closed += (_, _) => tcs.TrySetResult(dialog._accepted);
                dialog.Show();
                await tcs.Task;
            }

            return dialog._accepted ? dialog.InputText : null;
        }

        private void OnOkClick(object? sender, RoutedEventArgs e)
        {
            _accepted = true;
            Close();
        }

        private void OnCancelClick(object? sender, RoutedEventArgs e)
        {
            _accepted = false;
            Close();
        }

        private void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                _accepted = false;
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && !InputBox.AcceptsReturn)
            {
                _accepted = true;
                Close();
                e.Handled = true;
            }
        }
    }
}
