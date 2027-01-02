using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace BulkCrapUninstaller.Avalonia.Views.Dialogs
{
    public static class WindowHelper
    {
        /// <summary>Main window that owns message boxes started from non-UI code paths.</summary>
        public static Window? DefaultOwner { get; set; }

        /// <summary>Best available owner window: the active window, or the main window.</summary>
        public static Window? GetActiveWindow()
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var active = desktop.Windows.FirstOrDefault(x => x.IsActive && x.IsVisible);
                if (active != null) return active;
                var visible = desktop.Windows.LastOrDefault(x => x.IsVisible);
                if (visible != null) return visible;
            }

            return DefaultOwner;
        }
    }
}
