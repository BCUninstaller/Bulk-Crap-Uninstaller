using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests.Factory
{
    [TestClass]
    public class SquirrelDetectionTests
    {
        private readonly List<string> _tempDirectories = new();

        [TestCleanup]
        public void Cleanup()
        {
            foreach (var directory in _tempDirectories)
            {
                try
                {
                    if (Directory.Exists(directory))
                        Directory.Delete(directory, true);
                }
                catch
                {
                    // Best effort cleanup
                }
            }
            _tempDirectories.Clear();
        }

        private string CreateTempDirectory()
        {
            var path = Path.Combine(Path.GetTempPath(), "bcu-squirrel-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            _tempDirectories.Add(path);
            return path;
        }

        private static string CreateSquirrelRoot(params string[] markers)
        {
            var root = Path.Combine(Path.GetTempPath(), "bcu-squirrel-tests-" + Guid.NewGuid().ToString("N"), "TestApp");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, SquirrelTools.UpdateExeFileName), string.Empty);
            foreach (var marker in markers)
            {
                if (marker.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                    File.WriteAllText(Path.Combine(root, marker), string.Empty);
                else
                    Directory.CreateDirectory(Path.Combine(root, marker));
            }
            return root;
        }

        private string CreateTrackedSquirrelRoot(params string[] markers)
        {
            var root = CreateSquirrelRoot(markers);
            _tempDirectories.Add(Directory.GetParent(root)!.FullName);
            return root;
        }

        private static string LocalAppDataSquirrelUpdateExe(string vendor = "TestVendor", string app = "TestApp")
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), vendor, app);
            return Path.Combine(root, SquirrelTools.UpdateExeFileName);
        }

        [TestMethod]
        public void IsSquirrelUninstallerCommand_DetectsUpdateExeUninstallInLocalAppData()
        {
            var exe = LocalAppDataSquirrelUpdateExe();
            var exeWithSpaces = LocalAppDataSquirrelUpdateExe("Test Vendor", "Test App");

            Assert.IsTrue(SquirrelTools.IsSquirrelUninstallerCommand($"\"{exe}\" --uninstall -s"));
            Assert.IsTrue(SquirrelTools.IsSquirrelUninstallerCommand($"{exe} --uninstall --silent"));
            Assert.IsTrue(SquirrelTools.IsSquirrelUninstallerCommand($"\"{exe}\" --uninstall"));
            Assert.IsTrue(SquirrelTools.IsSquirrelUninstallerCommand($"\"{exe}\" --UNINSTALL"));
            Assert.IsTrue(SquirrelTools.IsSquirrelUninstallerCommand($"{exeWithSpaces} --uninstall -s"));
        }

        [TestMethod]
        public void IsSquirrelUninstallerCommand_RejectsOtherCommands()
        {
            var exe = LocalAppDataSquirrelUpdateExe();

            Assert.IsFalse(SquirrelTools.IsSquirrelUninstallerCommand(null));
            Assert.IsFalse(SquirrelTools.IsSquirrelUninstallerCommand(string.Empty));
            Assert.IsFalse(SquirrelTools.IsSquirrelUninstallerCommand($"\"{exe}\" --install"));
            Assert.IsFalse(SquirrelTools.IsSquirrelUninstallerCommand($"\"{exe}\""));
            Assert.IsFalse(SquirrelTools.IsSquirrelUninstallerCommand($"\"{Path.Combine(Path.GetDirectoryName(exe)!, "Other.exe")}\" --uninstall"));
            Assert.IsFalse(SquirrelTools.IsSquirrelUninstallerCommand("\"C:\\Program Files\\Vendor\\App\\Update.exe\" --uninstall -s"));
        }

        [TestMethod]
        public void GetUninstallerType_DetectsSquirrelCommand()
        {
            var exe = LocalAppDataSquirrelUpdateExe();

            Assert.AreEqual(UninstallerType.Squirrel, UninstallerTypeAdder.GetUninstallerType($"\"{exe}\" --uninstall -s"));
            Assert.AreEqual(UninstallerType.Squirrel, UninstallerTypeAdder.GetUninstallerType($"{exe} --uninstall"));
            Assert.AreEqual(UninstallerType.Unknown, UninstallerTypeAdder.GetUninstallerType($"\"{exe}\" --install"));
            Assert.AreEqual(UninstallerType.Unknown, UninstallerTypeAdder.GetUninstallerType("\"C:\\Program Files\\Vendor\\App\\Update.exe\" --uninstall -s"));
        }

        [TestMethod]
        public void FindSquirrelRoot_DetectsRootFromUpdateExeAndMarkers()
        {
            var root = CreateTrackedSquirrelRoot(SquirrelTools.SquirrelSetupLogName, "app-1.0.0");
            var packagesVersion = Path.Combine(root, SquirrelTools.PackagesDirectoryName, "1.0.0");
            Directory.CreateDirectory(packagesVersion);

            Assert.AreEqual(root, SquirrelTools.FindSquirrelRoot(root));
            Assert.AreEqual(root, SquirrelTools.FindSquirrelRoot(Path.Combine(root, "app-1.0.0")));
            Assert.AreEqual(root, SquirrelTools.FindSquirrelRoot(packagesVersion));
            Assert.AreEqual(root, SquirrelTools.FindSquirrelRoot(Path.Combine(root, SquirrelTools.UpdateExeFileName)));
        }

        [TestMethod]
        public void FindSquirrelRoot_SupportsGithubDesktopStyleLayoutWithoutSetupLog()
        {
            var root = CreateTrackedSquirrelRoot("app-3.7.0", SquirrelTools.PackagesDirectoryName, SquirrelTools.SquirrelShortcutLogName);

            Assert.AreEqual(root, SquirrelTools.FindSquirrelRoot(root));
        }

        [TestMethod]
        public void FindSquirrelRoot_RequiresUpdateExeAndMarkerForClassification()
        {
            var updateExeOnly = CreateTrackedSquirrelRoot();
            Assert.IsNull(SquirrelTools.FindSquirrelRoot(updateExeOnly));

            var markerOnly = CreateTempDirectory();
            File.WriteAllText(Path.Combine(markerOnly, SquirrelTools.SquirrelSetupLogName), string.Empty);
            Assert.IsNull(SquirrelTools.FindSquirrelRoot(markerOnly));

            Assert.AreEqual(updateExeOnly, SquirrelTools.FindSquirrelRoot(updateExeOnly, false));
            Assert.AreEqual(markerOnly, SquirrelTools.FindSquirrelRoot(markerOnly, false));
            Assert.IsNull(SquirrelTools.FindSquirrelRoot(""));
            Assert.IsNull(SquirrelTools.FindSquirrelRoot(null));
        }

        [TestMethod]
        public void AddMissingInformation_ClassifiesSquirrelEntries()
        {
            var exe = LocalAppDataSquirrelUpdateExe();
            var adder = new UninstallerTypeAdder();

            var fromUninstallString = new ApplicationUninstallerEntry
            {
                UninstallString = $"\"{exe}\" --uninstall -s"
            };
            adder.AddMissingInformation(fromUninstallString);
            Assert.AreEqual(UninstallerType.Squirrel, fromUninstallString.UninstallerKind);

            var root = CreateTrackedSquirrelRoot(SquirrelTools.SquirrelSetupLogName, SquirrelTools.PackagesDirectoryName);
            var fromQuietString = new ApplicationUninstallerEntry
            {
                QuietUninstallString = $"\"{exe}\" --uninstall --silent",
                InstallLocation = root
            };
            adder.AddMissingInformation(fromQuietString);
            Assert.AreEqual(UninstallerType.Squirrel, fromQuietString.UninstallerKind);

            var fromInstallLocation = new ApplicationUninstallerEntry
            {
                InstallLocation = Path.Combine(root, SquirrelTools.PackagesDirectoryName)
            };
            adder.AddMissingInformation(fromInstallLocation);
            Assert.AreEqual(UninstallerType.Squirrel, fromInstallLocation.UninstallerKind);

            var fromInstallLocationWithOtherUninstallString = new ApplicationUninstallerEntry
            {
                UninstallString = "\"MissingUninstaller.exe\"",
                InstallLocation = root
            };
            adder.AddMissingInformation(fromInstallLocationWithOtherUninstallString);
            Assert.AreEqual(UninstallerType.Squirrel, fromInstallLocationWithOtherUninstallString.UninstallerKind);
        }

        [TestMethod]
        public void AddMissingInformation_StillUsesSimpleDeleteForUnknownInstallLocations()
        {
            var directory = CreateTempDirectory();
            var entry = new ApplicationUninstallerEntry
            {
                InstallLocation = directory
            };

            new UninstallerTypeAdder().AddMissingInformation(entry);

            Assert.AreEqual(UninstallerType.SimpleDelete, entry.UninstallerKind);
        }

        [TestMethod]
        public void SpecificUninstallerKindScanner_ReturnsSquirrelRootAsJunk()
        {
            var root = CreateTrackedSquirrelRoot(SquirrelTools.SquirrelSetupLogName, SquirrelTools.PackagesDirectoryName, "app-1.0.0");
            Directory.CreateDirectory(Path.Combine(root, SquirrelTools.PackagesDirectoryName, "1.0.0"));

            var entry = new ApplicationUninstallerEntry
            {
                DisplayName = "Test App",
                UninstallerKind = UninstallerType.Squirrel,
                InstallLocation = root,
                UninstallString = $"\"{Path.Combine(root, SquirrelTools.UpdateExeFileName)}\" --uninstall -s"
            };

            var scanner = new SpecificUninstallerKindScanner();
            scanner.Setup(new List<ApplicationUninstallerEntry> { entry });
            var junk = scanner.FindJunk(entry).ToList();

            Assert.AreEqual(1, junk.Count);
            var fileSystemJunk = junk[0] as FileSystemJunk;
            Assert.IsNotNull(fileSystemJunk);
            Assert.AreEqual(root, fileSystemJunk!.Path.FullName);
            Assert.IsTrue(fileSystemJunk.Confidence.ConfidenceParts.Contains(ConfidenceRecords.ExplicitConnection));
        }

        [TestMethod]
        public void SpecificUninstallerKindScanner_FindsSquirrelRootWhenUpdateExeIsAlreadyRemoved()
        {
            var root = CreateTrackedSquirrelRoot(SquirrelTools.SquirrelSetupLogName, SquirrelTools.PackagesDirectoryName);
            File.Delete(Path.Combine(root, SquirrelTools.UpdateExeFileName));

            var entry = new ApplicationUninstallerEntry
            {
                DisplayName = "Test App",
                UninstallerKind = UninstallerType.Squirrel,
                InstallLocation = root,
                UninstallString = $"\"{Path.Combine(root, SquirrelTools.UpdateExeFileName)}\" --uninstall -s"
            };

            var scanner = new SpecificUninstallerKindScanner();
            scanner.Setup(new List<ApplicationUninstallerEntry> { entry });
            var junk = scanner.FindJunk(entry).ToList();

            Assert.AreEqual(1, junk.Count);
            Assert.AreEqual(root, ((FileSystemJunk)junk[0]).Path.FullName);
        }

        [TestMethod]
        public void SpecificUninstallerKindScanner_ReturnsNothingWhenSquirrelRootIsGone()
        {
            var tempDir = CreateTempDirectory();
            var root = Path.Combine(tempDir, "TestApp");
            var entry = new ApplicationUninstallerEntry
            {
                DisplayName = "Test App",
                UninstallerKind = UninstallerType.Squirrel,
                InstallLocation = root,
                UninstallString = $"\"{Path.Combine(root, SquirrelTools.UpdateExeFileName)}\" --uninstall -s"
            };

            var scanner = new SpecificUninstallerKindScanner();
            scanner.Setup(new List<ApplicationUninstallerEntry> { entry });
            var junk = scanner.FindJunk(entry).ToList();

            Assert.AreEqual(0, junk.Count);
        }
    }
}
