using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class DirectoryFactoryTests
    {
        [TestMethod]
        public void TryCreateFromDirectory_SkipsLinkToInstallLocationOfListedApplication()
        {
            var root = Directory.CreateTempSubdirectory("BCU-test-");
            var scanned = Path.Combine(root.FullName, "Apps");
            var link = Path.Combine(scanned, "Foo");
            try
            {
                var installed = CreateApplicationFolder(Path.Combine(root.FullName, "Installed", "Foo"));
                var unregistered = CreateApplicationFolder(Path.Combine(scanned, "Bar"));
                CreateJunction(link, installed);
                var listed = new ApplicationUninstallerEntry { InstallLocation = installed };

                var results = DirectoryFactory.TryCreateFromDirectory(new DirectoryInfo(scanned), new[] { listed }).ToList();

                Assert.IsTrue(results.Any(x => IsSamePath(x.InstallLocation, unregistered)));
                Assert.IsFalse(results.Any(x => IsSamePath(x.InstallLocation, link)));
            }
            finally
            {
                // Remove the junction on its own first: a recursive delete tries to unmount it
                // as a volume mount point, which fails without admin rights.
                if (Directory.Exists(link))
                    Directory.Delete(link);
                root.Delete(true);
            }
        }

        private static string CreateApplicationFolder(string path)
        {
            Directory.CreateDirectory(path);
            File.Copy(Environment.ProcessPath!, Path.Combine(path, Path.GetFileName(path) + ".exe"));
            return path;
        }

        /// <summary>
        /// Junctions don't need admin rights or developer mode, unlike symbolic links.
        /// </summary>
        private static void CreateJunction(string link, string target)
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
            process!.WaitForExit();
            Assert.AreEqual(0, process.ExitCode, "Failed to create a junction");
        }

        private static bool IsSamePath(string a, string b)
        {
            return string.Equals(a?.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
    }
}
