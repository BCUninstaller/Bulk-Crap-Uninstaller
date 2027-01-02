using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>
    ///     Links and file names normally exposed through the WinForms Resources.resx.
    ///     Values are identical to the original application.
    /// </summary>
    public static class AppInfo
    {
        public const string GithubReleasesLink = "https://github.com/Klocman/Bulk-Crap-Uninstaller/releases";
        public const string DefaultUninstallListFilename = "Default.bcul";
        public const string TwitterLink = "https://twitter.com/intent/tweet?text=Check+out+this+cool+uninstaller+that+I+found!+sourceforge.net/projects/bulk-crap-uninstaller/";
        public const string LicenceFilename = "Licence.txt";
        public const string GithubIssuesLink = "https://github.com/Klocman/Bulk-Crap-Uninstaller/issues";
        public const string GithubNewIssueLink = "https://github.com/Klocman/Bulk-Crap-Uninstaller/issues/new";
        public const string DonateLink = "http://klocmansoftware.weebly.com/donate.html";
        public const string SubmitFeedbackLink = "https://github.com/Klocman/Bulk-Crap-Uninstaller/discussions";
        public const string HelpFilename = "BCU_manual.html";
        public const string PrivacyPolicyFilename = "PrivacyPolicy.txt";
        public const string ContactUrl = "https://github.com/Klocman/Bulk-Crap-Uninstaller/discussions";
        public const string ReviewLink = "https://dappcdn.com/download/utilities/bulk-crap-uninstaller";
        public const string HomepageUrl = "https://www.bcuninstaller.com/";
        public const string GithubLink = "https://github.com/Klocman/Bulk-Crap-Uninstaller";
        public const string TranslateLink = "https://github.com/Klocman/Bulk-Crap-Uninstaller/blob/master/CONTRIBUTING.md";

        public static string AssetUri(string fileName) => "avares://BCUninstaller/Assets/" + fileName;

        public static Bitmap? TryLoadBitmap(string fileName)
        {
            try
            {
                using var stream = AssetLoader.Open(new Uri(AssetUri(fileName)));
                return new Bitmap(stream);
            }
            catch
            {
                return null;
            }
        }

        public static Stream OpenAsset(string fileName)
        {
            return AssetLoader.Open(new Uri(AssetUri(fileName)));
        }

        public static WindowIcon? LoadWindowIcon()
        {
            try
            {
                using var stream = OpenAsset("logo.ico");
                return new WindowIcon(stream);
            }
            catch
            {
                return null;
            }
        }
    }
}
