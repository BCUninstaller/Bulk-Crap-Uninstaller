using Klocman.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class FastSizeGeneratorTests
    {
        private const int FileBytes = 64 * 1024;
        private readonly List<string> _junctions = new();
        private string _root;

        [TestInitialize]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "BcuSizeTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TestCleanup]
        public void Cleanup()
        {
            // Recursive delete can fail on junctions, so remove them first
            foreach (var junction in _junctions)
                Directory.Delete(junction);

            Directory.Delete(_root, true);
        }

        [TestMethod]
        public void GetDirectorySize_AddsUpFilesInSubdirectories()
        {
            AddFile("app");
            AddFile(@"app\sub\folder");

            AssertSize(2, "app");
        }

        [TestMethod]
        public void GetDirectorySize_DoesNotFollowJunctionsInside()
        {
            AddFile(@"app\real");
            AddJunction(@"app\link", @"app\real");

            AssertSize(1, "app");
        }

        [TestMethod]
        public void GetDirectorySize_MeasuresTargetWhenDirectoryItselfIsJunction()
        {
            // Scoop points its "current" directories at the installed version like this
            AddFile("1.0");
            AddJunction("current", "1.0");

            AssertSize(1, "current");
        }

        [TestMethod]
        public void GetDirectorySize_CountsFilesWithLongPaths()
        {
            var part = new string('d', 60);
            AddFile("app");
            AddFile(Path.Combine("app", part, part, part, part, part));

            AssertSize(2, "app");
        }

        private void AddFile(string directory)
        {
            var path = Path.Combine(_root, directory);
            Directory.CreateDirectory(path);
            File.WriteAllBytes(Path.Combine(path, "file.bin"), new byte[FileBytes]);
        }

        private void AddJunction(string link, string target)
        {
            // Unlike symbolic links, junctions can be created without admin rights
            var startInfo = new ProcessStartInfo("cmd.exe",
                $"/c mklink /J \"{Path.Combine(_root, link)}\" \"{Path.Combine(_root, target)}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (var process = Process.Start(startInfo))
            {
                process.WaitForExit();
                Assert.AreEqual(0, process.ExitCode, "Failed to create a junction");
            }
            _junctions.Add(Path.Combine(_root, link));
        }

        private void AssertSize(int expectedFiles, string directory)
        {
            Assert.AreEqual(FileSize.FromBytes(expectedFiles * FileBytes),
                FastSizeGenerator.GetDirectorySize(Path.Combine(_root, directory)));
        }
    }
}
