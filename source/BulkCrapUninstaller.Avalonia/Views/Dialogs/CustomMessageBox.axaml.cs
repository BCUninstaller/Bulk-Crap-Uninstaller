using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using BulkCrapUninstaller.Avalonia.Core;
using Klocman.Forms.Tools;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    public enum MsgIcon
    {
        None,
        Info,
        Warning,
        Error,
        Question
    }

    public enum PressedButton
    {
        None,
        Right,
        Middle,
        Left
    }

    public sealed class MsgBoxCheckboxSettings
    {
        public MsgBoxCheckboxSettings(string text, bool initialState = false)
        {
            Text = text;
            InitialState = initialState;
        }

        public string Text { get; }
        public bool InitialState { get; }
        public bool DisableLeftButton { get; set; }
        public bool DisableMiddleButton { get; set; }
        public bool DisableRightButton { get; set; }
        public bool? Result { get; internal set; }
    }

    public sealed class MsgBoxSettings
    {
        public MsgBoxSettings(string title, string heading, string explanation, MsgIcon icon, string rightButton)
            : this(title, heading, explanation, icon, null, null, rightButton)
        {
        }

        public MsgBoxSettings(string title, string heading, string explanation, MsgIcon icon,
            string? middleButton, string rightButton)
            : this(title, heading, explanation, icon, null, middleButton, rightButton)
        {
        }

        public MsgBoxSettings(string title, string heading, string explanation, MsgIcon icon,
            string? leftButton, string? middleButton, string rightButton)
        {
            Title = title ?? string.Empty;
            Heading = heading ?? string.Empty;
            Explanation = explanation ?? string.Empty;
            Icon = icon;
            LeftButton = leftButton;
            MiddleButton = middleButton;
            RightButton = rightButton ?? Buttons.ButtonOk;
        }

        public string Title { get; }
        public string Heading { get; }
        public string Explanation { get; }
        public MsgIcon Icon { get; }
        public string? LeftButton { get; }
        public string? MiddleButton { get; }
        public string RightButton { get; }
        public bool AlwaysOnTop { get; set; }
    }

    /// <summary>
    ///     Fluent dark replacement for Klocman.Forms.CustomMessageBox (same 3-button layout and semantics).
    /// </summary>
    public partial class CustomMessageBox : Window
    {
        private readonly MsgBoxCheckboxSettings? _checkboxSettings;
        private Button? _defaultButton;

        public CustomMessageBox() : this(new MsgBoxSettings("BCUninstaller", "", "", MsgIcon.None, Buttons.ButtonOk))
        {
        }

        public CustomMessageBox(MsgBoxSettings settings, MsgBoxCheckboxSettings? checkboxSettings = null)
        {
            InitializeComponent();
            _checkboxSettings = checkboxSettings;
            Result = PressedButton.None;

            Title = settings.Title;
            HeadingText.Text = settings.Heading;
            ExplanationText.Text = settings.Explanation;
            ExplanationText.IsVisible = !string.IsNullOrWhiteSpace(settings.Explanation);
            DetailsText.Text = settings.Explanation;
            DetailsBorder.IsVisible = false;

            IconImage.IsVisible = settings.Icon != MsgIcon.None;
            var iconFile = settings.Icon switch
            {
                MsgIcon.Info or MsgIcon.Question => "information.png",
                MsgIcon.Warning => "warning.png",
                MsgIcon.Error => "stop.png",
                _ => null
            };
            if (iconFile != null)
                IconImage.Source = AppInfo.TryLoadBitmap(iconFile);

            Topmost = settings.AlwaysOnTop;

            // Buttons
            if (!string.IsNullOrEmpty(settings.LeftButton))
            {
                LeftButton.Content = settings.LeftButton;
                LeftButton.IsVisible = true;
            }
            else
            {
                LeftButton.IsVisible = false;
            }

            if (!string.IsNullOrEmpty(settings.MiddleButton))
            {
                MiddleButton.Content = settings.MiddleButton;
                MiddleButton.IsVisible = true;
            }
            else
            {
                MiddleButton.IsVisible = false;
            }

            RightButton.Content = settings.RightButton;
            RightButton.IsVisible = true;

            if (checkboxSettings != null)
            {
                RememberCheckBox.Content = checkboxSettings.Text;
                RememberCheckBox.IsChecked = checkboxSettings.InitialState;
                RememberCheckBox.IsVisible = true;
                ApplyCheckboxState();
            }

            // Accent style on the default (accept) button; the default is the middle button when present, otherwise right.
            _defaultButton = MiddleButton.IsVisible ? MiddleButton : RightButton;
            _defaultButton.Classes.Add("accent");
            UpdateDefaultButtonState();

            if (settings.Icon == MsgIcon.Warning || settings.Icon == MsgIcon.Error)
            {
                try { System.Media.SystemSounds.Exclamation.Play(); } catch { /* not critical */ }
            }
        }

        public PressedButton Result { get; private set; }

        /// <summary>Optional block of details (monospace-friendly multi-line text) shown in a scrollable panel.</summary>
        public void SetDetails(string details)
        {
            if (string.IsNullOrWhiteSpace(details)) return;
            ExplanationText.IsVisible = false;
            DetailsText.Text = details;
            DetailsBorder.IsVisible = true;
        }

        private void ApplyCheckboxState()
        {
            if (_checkboxSettings == null) return;
            var enabled = RememberCheckBox.IsChecked != true;
            if (_checkboxSettings.DisableLeftButton) LeftButton.IsEnabled = enabled;
            if (_checkboxSettings.DisableMiddleButton) MiddleButton.IsEnabled = enabled;
            if (_checkboxSettings.DisableRightButton) RightButton.IsEnabled = enabled;
            UpdateDefaultButtonState();
        }

        private void UpdateDefaultButtonState()
        {
            // Preferred default: middle button if visible, otherwise right button.
            var preferred = MiddleButton.IsVisible ? MiddleButton : RightButton;
            if (preferred.IsEnabled)
            {
                _defaultButton = preferred;
                return;
            }

            foreach (var candidate in new[] { RightButton, LeftButton, MiddleButton })
            {
                if (candidate.IsVisible && candidate.IsEnabled)
                {
                    _defaultButton = candidate;
                    return;
                }
            }

            _defaultButton = null;
        }

        private void OnRememberChanged(object? sender, RoutedEventArgs e)
        {
            ApplyCheckboxState();
        }

        private void OnLeftClick(object? sender, RoutedEventArgs e) => CloseWith(PressedButton.Left);
        private void OnMiddleClick(object? sender, RoutedEventArgs e) => CloseWith(PressedButton.Middle);
        private void OnRightClick(object? sender, RoutedEventArgs e) => CloseWith(PressedButton.Right);

        private void CloseWith(PressedButton result)
        {
            Result = result;
            if (_checkboxSettings != null && result != PressedButton.None)
                _checkboxSettings.Result = RememberCheckBox.IsChecked == true;
            Close();
        }

        private void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Result = PressedButton.None;
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (_defaultButton == RightButton) CloseWith(PressedButton.Right);
                else if (_defaultButton == MiddleButton) CloseWith(PressedButton.Middle);
                else if (_defaultButton == LeftButton) CloseWith(PressedButton.Left);
                e.Handled = true;
            }
        }

        /// <summary>Shows the dialog modally and returns the pressed button.</summary>
        public static async Task<PressedButton> ShowDialogAsync(Window? owner, MsgBoxSettings settings,
            MsgBoxCheckboxSettings? checkboxSettings = null, bool showDetailsBox = false)
        {
            var dialog = new CustomMessageBox(settings, checkboxSettings);
            if (showDetailsBox)
                dialog.SetDetails(settings.Explanation);

            owner ??= WindowHelper.GetActiveWindow();
            if (owner != null && owner.IsVisible)
            {
                await dialog.ShowDialog(owner);
            }
            else
            {
                var tcs = new TaskCompletionSource<PressedButton>();
                dialog.Closed += (_, _) => tcs.TrySetResult(dialog.Result);
                dialog.Show();
                await tcs.Task;
            }

            return dialog.Result;
        }
    }
}
