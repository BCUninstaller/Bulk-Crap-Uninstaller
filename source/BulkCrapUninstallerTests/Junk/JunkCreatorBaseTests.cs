using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders;

namespace BulkCrapUninstallerTests.Junk
{
    [TestClass]
    public class JunkCreatorBaseTests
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
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }

        private static FileSystemJunk GetNode(string directory, params string[] otherInstallLocations)
        {
            return new TestCreator().GetNode(otherInstallLocations, directory);
        }

        [TestMethod]
        public void GetJunkNodeFromLocation_ExistingUserDirectory_IsOfferedWithExplicitConnection()
        {
            var node = GetNode(_tempDir);

            Assert.IsNotNull(node);
            Assert.AreEqual(Path.GetFullPath(_tempDir), node.Path.FullName);
            Assert.IsTrue(node.Confidence.ConfidenceParts.Contains(ConfidenceRecords.ExplicitConnection));
            Assert.IsFalse(node.Confidence.ConfidenceParts.Contains(ConfidenceRecords.DirectoryStillUsed));
        }

        [TestMethod]
        public void GetJunkNodeFromLocation_DirectoryUsedByAnotherApplication_IsMarkedStillUsed()
        {
            var node = GetNode(_tempDir, Path.Combine(_tempDir, "OtherApp"));

            Assert.IsNotNull(node);
            Assert.IsTrue(node.Confidence.ConfidenceParts.Contains(ConfidenceRecords.DirectoryStillUsed));
        }

        [TestMethod]
        public void GetJunkNodeFromLocation_MissingDirectory_IsNotOffered()
        {
            Assert.IsNull(GetNode(Path.Combine(_tempDir, "Missing")));
        }

        [TestMethod]
        public void GetJunkNodeFromLocation_DriveRoot_IsNotOffered()
        {
            Assert.IsNull(GetNode(Path.GetPathRoot(_tempDir)));
        }

        [TestMethod]
        public void GetJunkNodeFromLocation_WindowsDirectory_IsNotOffered()
        {
            var windows = Environment.GetEnvironmentVariable("SystemRoot");

            Assert.IsNull(GetNode(windows));
            Assert.IsNull(GetNode(Path.Combine(windows, "System32")));
        }

        [TestMethod]
        [Ignore("See pull request 1024: the Windows directory check is case-sensitive, so a lower or upper case path is offered")]
        public void GetJunkNodeFromLocation_WindowsDirectoryWithDifferentCase_IsNotOffered()
        {
            var windows = Environment.GetEnvironmentVariable("SystemRoot");
            var swapped = new string(windows.Select(c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)).ToArray());

            Assert.IsNull(GetNode(Path.Combine(swapped, "System32")));
        }

        [TestMethod]
        public void CheckIfDirIsStillUsed_OtherInstallLocationInsideDirectory_ReturnsTrue()
        {
            Assert.IsTrue(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\Apps\Suite", [@"C:\Apps\Suite\Module\"]));
            Assert.IsTrue(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\APPS\SUITE", [@"c:\apps\suite"]));
        }

        [TestMethod]
        public void CheckIfDirIsStillUsed_UnrelatedOrEmpty_ReturnsFalse()
        {
            Assert.IsFalse(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\Apps\Suite", [@"C:\Other\Suite"]));
            Assert.IsFalse(JunkCreatorBase.CheckIfDirIsStillUsed(@"C:\Apps\Suite", []));
            Assert.IsFalse(JunkCreatorBase.CheckIfDirIsStillUsed(string.Empty, [@"C:\Apps\Suite"]));
        }

        private sealed class TestCreator : JunkCreatorBase
        {
            public override string CategoryName => "Test";

            public override IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
            {
                throw new NotSupportedException();
            }

            public FileSystemJunk GetNode(IEnumerable<string> otherInstallLocations, string directory)
            {
                return GetJunkNodeFromLocation(otherInstallLocations, directory, new ApplicationUninstallerEntry());
            }
        }
    }
}
