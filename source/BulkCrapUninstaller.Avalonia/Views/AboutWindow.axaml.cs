using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using Klocman.Extensions;
using Klocman.Tools;

namespace BulkCrapUninstaller.Avalonia.Views
{
    /// <summary>Avalonia port of Forms.Windows.AboutBox.</summary>
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            Icon = AppInfo.LoadWindowIcon();

            VersionLabel.Text = Program.AssemblyVersion.ToString();
            CreatorLabel.Text = AssemblyCompany;
            CopyrightLabel.Text = AssemblyCopyright;
            Is64Label.Text = ProcessTools.Is64BitProcess.ToYesNo();
            IsInstalledLabel.Text = Program.IsInstalled.ToYesNo();

            Assembly.GetExecutingAssembly().Modules.First().GetPEKind(out _, out var machine);
            string architecture;
            if (Enum.IsDefined(typeof(ImageFileMachine), machine))
                architecture = Enum.GetName(typeof(ImageFileMachine), machine) ?? machine.ToString();
            else // Work around .NET not having WoA64 definitions in GetPEKind
                architecture = "ARM64";
            ArchitectureLabel.Text = architecture;

            var translationCredits = new[]
            {
                new { culture = CultureInfo.GetCultureInfo("en"), translator = "Marcin Szeniak" },
                new { culture = CultureInfo.GetCultureInfo("ar"), translator = "MFM Dawdeh" },
                new { culture = CultureInfo.GetCultureInfo("cs-CZ"), translator = "Richard Kahl" },
                new { culture = CultureInfo.GetCultureInfo("de"), translator = "Dieter Hummel, Thomas Werk" },
                new { culture = CultureInfo.GetCultureInfo("el"), translator = "buglocker" },
                new { culture = CultureInfo.GetCultureInfo("es"), translator = "MS-PC2, Freddynic159, Emilio J. Grao" },
                new { culture = CultureInfo.GetCultureInfo("fr"), translator = "Thierry Delaunay, Orphée V." },
                new { culture = CultureInfo.GetCultureInfo("hu"), translator = "Phoenix (Döbröntei Sándor)" },
                new { culture = CultureInfo.GetCultureInfo("it"), translator = "Luca Carrabba (luca.carrabba@yahoo.com)" },
                new { culture = CultureInfo.GetCultureInfo("ja"), translator = "KKbion" },
                new { culture = CultureInfo.GetCultureInfo("ko-KR"), translator = "ptrsk" },
                new { culture = CultureInfo.GetCultureInfo("nl"), translator = "Jaap Kramer" },
                new { culture = CultureInfo.GetCultureInfo("pl"), translator = "Marcin Szeniak" },
                new { culture = CultureInfo.GetCultureInfo("pt-PT"), translator = "Artur Álvaro Pereira" },
                new { culture = CultureInfo.GetCultureInfo("pt-BR"), translator = "Silvio Corral" },
                new { culture = CultureInfo.GetCultureInfo("ru"), translator = "wvxwxvw, Kommprog" },
                new { culture = CultureInfo.GetCultureInfo("sl"), translator = "Jadran Rudec" },
                new { culture = CultureInfo.GetCultureInfo("sv"), translator = "@glecas" },
                new { culture = CultureInfo.GetCultureInfo("tr"), translator = "Harun Güngör, @DogancanYr" },
                new { culture = CultureInfo.GetCultureInfo("uk"), translator = "Serhii Horoshko" },
                new { culture = CultureInfo.GetCultureInfo("vi"), translator = "wanwanvxt / Vũ Xuân Trường" },
                new { culture = CultureInfo.GetCultureInfo("zh-Hans"), translator = "cc713" },
                new { culture = CultureInfo.GetCultureInfo("zh-Hant"), translator = "Henryliu880922" }
            };
            TranslatorsList.ItemsSource = translationCredits
                .Select(x => x.culture.DisplayName + " - " + x.translator)
                .OrderBy(x => x)
                .ToList();
        }

        public static string AssemblyCompany
        {
            get
            {
                var attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyCompanyAttribute), false);
                return attributes.Length == 0 ? string.Empty : ((AssemblyCompanyAttribute)attributes[0]).Company;
            }
        }

        public static string AssemblyCopyright
        {
            get
            {
                var attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyCopyrightAttribute), false);
                return attributes.Length == 0 ? string.Empty : ((AssemblyCopyrightAttribute)attributes[0]).Copyright;
            }
        }

        private void OnLinkClick(object? sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string url })
            {
                try
                {
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex);
                }
            }
        }

        private void OnCloseClick(object? sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
