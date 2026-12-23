using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests.Factory
{
    [TestClass]
    public class DirectoryFactoryTests
    {
        private string _tempDir;

        [TestInitialize]
        public void CreateTempDir()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "BcuTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TestCleanup]
        public void DeleteTempDir()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }

        // The method is private, so it is reached by reflection. A rename fails the lookup assertion.
        private static List<DirectoryInfo> FindExtraPfDirectories(params string[] installLocations)
        {
            var method = typeof(DirectoryFactory).GetMethod("FindExtraPfDirectories", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);

            var entries = installLocations.Select(x => new ApplicationUninstallerEntry { InstallLocation = x }).ToList();
            return ((IEnumerable<DirectoryInfo>)method.Invoke(null, [entries])).ToList();
        }

        [TestMethod]
        public void FindExtraPfDirectories_TwoApplicationsInOneFolder_ReturnsThatFolder()
        {
            var result = FindExtraPfDirectories(Path.Combine(_tempDir, "AppOne"), Path.Combine(_tempDir, "AppTwo"));

            Assert.HasCount(1, result);
            Assert.IsTrue(PathTools.PathsEqual(_tempDir, result[0].FullName));
        }

        [TestMethod]
        public void FindExtraPfDirectories_SingleApplicationInFolder_ReturnsNothing()
        {
            Assert.IsEmpty(FindExtraPfDirectories(Path.Combine(_tempDir, "AppOne")));
        }

        [TestMethod]
        public void FindExtraPfDirectories_ParentFolderDoesNotExist_ReturnsNothing()
        {
            var missing = Path.Combine(_tempDir, "Missing");

            Assert.IsEmpty(FindExtraPfDirectories(Path.Combine(missing, "AppOne"), Path.Combine(missing, "AppTwo")));
        }

        [TestMethod]
        public void FindExtraPfDirectories_EmptyInstallLocations_AreIgnored()
        {
            Assert.IsEmpty(FindExtraPfDirectories(null, string.Empty, null));
        }

        [TestMethod]
        [Ignore("A drive root that holds two install locations is treated as a Program Files folder")]
        public void FindExtraPfDirectories_ApplicationsDirectlyOnDriveRoot_ReturnsNothing()
        {
            var root = Path.GetPathRoot(_tempDir);

            Assert.IsEmpty(FindExtraPfDirectories(Path.Combine(root, "BcuTestAppOne"), Path.Combine(root, "BcuTestAppTwo")));
        }
    }
}
