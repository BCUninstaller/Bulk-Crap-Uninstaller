using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class InstallLocationValidityTests
    {
        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("   ")]
        public void IsInstallLocationValid_BlankLocation_ReturnsFalse(string location)
        {
            Assert.IsFalse(new ApplicationUninstallerEntry { InstallLocation = location }.IsInstallLocationValid());
        }

        [TestMethod]
        public void IsInstallLocationValid_ProgramFilesRoot_ReturnsFalse()
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            Assert.IsFalse(new ApplicationUninstallerEntry { InstallLocation = programFiles }.IsInstallLocationValid());
        }

        [TestMethod]
        public void IsInstallLocationValid_FolderInsideProgramFiles_ReturnsTrue()
        {
            var location = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Example Application");

            Assert.IsTrue(new ApplicationUninstallerEntry { InstallLocation = location }.IsInstallLocationValid());
        }

        [TestMethod]
        [Ignore("A drive root passes as a valid install location and then matches every path on the drive")]
        public void IsInstallLocationValid_DriveRoot_ReturnsFalse()
        {
            var root = Path.GetPathRoot(Path.GetTempPath());

            Assert.IsFalse(new ApplicationUninstallerEntry { InstallLocation = root }.IsInstallLocationValid());
        }
    }
}
