using System;
using System.Diagnostics;
using System.IO;
using UninstallTools.Factory;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests.Functions
{
    [TestClass]
    public class FactoryToolsTests
    {
        private static string CmdPath => Path.Combine(Environment.SystemDirectory, "cmd.exe");

        [TestMethod]
        public void StartHelperAndReadOutput_ReturnsOutputForSuccessfulHelper()
        {
            var result = FactoryTools.StartHelperAndReadOutput(CmdPath, "/c exit 0", TimeSpan.FromSeconds(10));

            Assert.IsNotNull(result);
        }

        [TestMethod]
        public void StartHelperAndReadOutput_ReturnsNullForFailedHelper()
        {
            var result = FactoryTools.StartHelperAndReadOutput(CmdPath, "/c exit 1", TimeSpan.FromSeconds(10));

            Assert.IsNull(result);
        }

        [TestMethod]
        public void StartHelperAndReadOutput_ReturnsNullForMissingHelper()
        {
            var result = FactoryTools.StartHelperAndReadOutput("missing-helper-that-does-not-exist.exe", string.Empty, TimeSpan.FromSeconds(10));

            Assert.IsNull(result);
        }

        [TestMethod]
        public void StartHelperAndReadOutput_TerminatesHelperAfterTimeout()
        {
            var stopwatch = Stopwatch.StartNew();

            var result = FactoryTools.StartHelperAndReadOutput(CmdPath, "/c ping -n 15 127.0.0.1", TimeSpan.FromMilliseconds(500));

            stopwatch.Stop();

            Assert.IsNull(result);
            Assert.IsTrue(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(400),
                $"Helper should have run for at least the timeout, but the call took {stopwatch.Elapsed}.");
            Assert.IsTrue(stopwatch.Elapsed < TimeSpan.FromSeconds(8),
                $"Helper should have been terminated after the timeout, but the call took {stopwatch.Elapsed}.");
        }
    }
}