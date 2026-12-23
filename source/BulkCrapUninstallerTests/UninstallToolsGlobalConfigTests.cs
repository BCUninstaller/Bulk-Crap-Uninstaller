using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class UninstallToolsGlobalConfigTests
    {
        private string _tempDir;

        [TestInitialize]
        public void CreateTempDir()
        {
            var systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (Path.GetTempPath().StartsWith(systemRoot, StringComparison.OrdinalIgnoreCase))
                Assert.Inconclusive("The temp folder is inside the Windows directory.");

            _tempDir = Path.Combine(Path.GetTempPath(), "BcuTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TestCleanup]
        public void DeleteTempDir()
        {
            if (!Directory.Exists(_tempDir)) return;

            foreach (var dir in new DirectoryInfo(_tempDir).GetDirectories("*", SearchOption.AllDirectories))
                dir.Attributes = FileAttributes.Directory;
            Directory.Delete(_tempDir, true);
        }

        [TestMethod]
        public void IsSystemDirectory_WindowsDirectoryAndChildren_ReturnsTrue()
        {
            var windows = Environment.GetEnvironmentVariable("SystemRoot");

            Assert.IsTrue(UninstallToolsGlobalConfig.IsSystemDirectory(windows));
            Assert.IsTrue(UninstallToolsGlobalConfig.IsSystemDirectory(Path.Combine(windows, "System32")));
            Assert.IsTrue(UninstallToolsGlobalConfig.IsSystemDirectory(Path.Combine(windows, "System32").ToLowerInvariant()));
        }

        [TestMethod]
        [DataRow("Microsoft")]
        [DataRow("microsoft")]
        [DataRow("Common Files")]
        [DataRow("WindowsApps")]
        [DataRow("Installer")]
        public void IsSystemDirectory_BlacklistedName_ReturnsTrue(string name)
        {
            var path = Path.Combine(_tempDir, name);
            Directory.CreateDirectory(path);

            Assert.IsTrue(UninstallToolsGlobalConfig.IsSystemDirectory(path));
        }

        [TestMethod]
        public void IsSystemDirectory_DirectoryWithSystemAttribute_ReturnsTrue()
        {
            var path = Path.Combine(_tempDir, "Flagged");
            Directory.CreateDirectory(path);
            File.SetAttributes(path, FileAttributes.Directory | FileAttributes.System);

            Assert.IsTrue(UninstallToolsGlobalConfig.IsSystemDirectory(path));
        }

        [TestMethod]
        public void IsSystemDirectory_OrdinaryUserDirectory_ReturnsFalse()
        {
            var path = Path.Combine(_tempDir, "Example Application");
            Directory.CreateDirectory(path);

            Assert.IsFalse(UninstallToolsGlobalConfig.IsSystemDirectory(path));
        }

        [TestMethod]
        public void IsSystemDirectory_NullOrEmpty_ReturnsFalse()
        {
            Assert.IsFalse(UninstallToolsGlobalConfig.IsSystemDirectory((string)null));
            Assert.IsFalse(UninstallToolsGlobalConfig.IsSystemDirectory(string.Empty));
        }

        [TestMethod]
        public void IsSystemDirectory_MissingDirectory_IsTreatedAsProtected()
        {
            var path = Path.Combine(_tempDir, "Missing");

            Assert.IsTrue(UninstallToolsGlobalConfig.IsSystemDirectory(path));
        }
    }
}
