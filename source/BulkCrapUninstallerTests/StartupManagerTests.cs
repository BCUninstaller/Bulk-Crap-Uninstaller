using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Startup;
using UninstallTools.Startup.Service;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class StartupManagerTests
    {
        [TestMethod]
        public void GetPathToShowInExplorer_ShowsExecutableOfService()
        {
            var executable = Environment.ProcessPath!;
            var entry = new ServiceEntry("BCU-test", "BCU test service", $"\"{executable}\" -k test");

            var path = StartupManager.GetPathToShowInExplorer(entry);

            Assert.AreEqual(executable, path, true);
        }

        [TestMethod]
        public void GetPathToShowInExplorer_ShowsNothingWhenServiceExecutableIsMissing()
        {
            var missing = Path.Combine(Path.GetTempPath(), "BCU-test-" + Guid.NewGuid().ToString("N"), "missing.exe");
            var entry = new ServiceEntry("BCU-test", "BCU test service", $"\"{missing}\"");

            var path = StartupManager.GetPathToShowInExplorer(entry);

            Assert.IsNull(path);
        }
    }
}
