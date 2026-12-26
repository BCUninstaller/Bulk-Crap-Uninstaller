using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BulkCrapUninstaller.Avalonia.Views;

namespace BulkCrapUninstaller.Avalonia
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var args = desktop.Args ?? Array.Empty<string>();
                var startupMgr = args.Contains("/startupmanager", StringComparer.OrdinalIgnoreCase) ||
                                 args.Contains("/sm", StringComparer.OrdinalIgnoreCase);

                if (startupMgr)
                {
                    desktop.MainWindow = new StartupManagerWindow();
                }
                else
                {
                    desktop.MainWindow = new MainWindow();
                }
            }

            base.OnFrameworkInitializationCompleted();
        }
    }
}
