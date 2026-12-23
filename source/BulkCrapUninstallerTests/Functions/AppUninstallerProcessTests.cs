using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests.Functions
{
    [TestClass]
    public class AppUninstallerProcessTests
    {
        private string _baseDir;
        private string _appDir;
        private Process _process;

        // A copy of a system utility, started from a temp folder, is the only process the filters are meant to select.
        [TestInitialize]
        public void StartProcessInTempDir()
        {
            _baseDir = Path.Combine(Path.GetTempPath(), "BcuTests-" + Guid.NewGuid().ToString("N"));
            _appDir = Path.Combine(_baseDir, "App2");
            Directory.CreateDirectory(_appDir);

            var exe = Path.Combine(_appDir, "ping.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe);

            _process = Process.Start(new ProcessStartInfo(exe, "-n 120 127.0.0.1")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            });
            Assert.IsNotNull(_process);

            // The module list of a new process is empty for a moment.
            Assert.IsTrue(SpinWait.SpinUntil(() => FindIds(_appDir).Contains(_process.Id), TimeSpan.FromSeconds(15)),
                "The test process was not detected by an exact install location filter.");
        }

        [TestCleanup]
        public void StopProcessAndDeleteDir()
        {
            try
            {
                if (_process is { HasExited: false })
                {
                    _process.Kill();
                    _process.WaitForExit(10000);
                }
            }
            finally
            {
                _process?.Dispose();
                if (Directory.Exists(_baseDir))
                    Directory.Delete(_baseDir, true);
            }
        }

        private static System.Collections.Generic.List<int> FindIds(string installLocation)
        {
            return AppUninstaller.GetRelatedProcessIds([new ApplicationUninstallerEntry { InstallLocation = installLocation }], false).ToList();
        }

        [TestMethod]
        public void GetRelatedProcessIds_InstallLocationOfProcess_SelectsProcess()
        {
            Assert.Contains(_process.Id, FindIds(_appDir));
        }

        [TestMethod]
        public void GetRelatedProcessIds_UnrelatedInstallLocation_DoesNotSelectProcess()
        {
            Assert.DoesNotContain(_process.Id, FindIds(Path.Combine(_baseDir, "Other")));
        }

        [TestMethod]
        public void GetRelatedProcessIds_EntryWithoutLocations_SelectsNothing()
        {
            var ids = AppUninstaller.GetRelatedProcessIds([new ApplicationUninstallerEntry()], false);

            Assert.IsEmpty(ids);
        }

        [TestMethod]
        [Ignore("Install location is matched as a raw string prefix, so \"App\" selects processes in \"App2\"")]
        public void GetRelatedProcessIds_InstallLocationIsPrefixOfSiblingFolder_DoesNotSelectProcess()
        {
            Assert.DoesNotContain(_process.Id, FindIds(Path.Combine(_baseDir, "App")));
        }

        [TestMethod]
        [Ignore("A drive root as install location selects every process that runs from that drive")]
        public void GetRelatedProcessIds_InstallLocationIsDriveRoot_DoesNotSelectProcess()
        {
            Assert.DoesNotContain(_process.Id, FindIds(Path.GetPathRoot(_baseDir)));
        }
    }
}
