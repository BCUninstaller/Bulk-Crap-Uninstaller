using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32.TaskScheduler;
using UninstallTools.Startup.Task;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class TaskEntryFactoryTests
    {
        [TestMethod]
        public void GetTaskStartupEntries_FindsTasksInSubfolders()
        {
            using var folder = new TemporaryTaskFolder();
            var taskName = folder.AddTask();

            var entry = FindEntry(folder, taskName);

            Assert.IsNotNull(entry);
            Assert.AreEqual(folder.ExecutablePath, entry.CommandFilePath, true);
        }

        [TestMethod]
        public void GetTaskStartupEntries_SkipsWindowsOwnTasks()
        {
            if (TaskService.Instance.GetFolder(@"\Microsoft\Windows") == null)
                Assert.Inconclusive(@"No \Microsoft\Windows task folder on this system");

            using var folder = new TemporaryTaskFolder();
            var taskName = folder.AddTask();

            var entries = TaskEntryFactory.GetTaskStartupEntries().ToList();

            Assert.IsTrue(entries.Any(x => IsEntryOf(x, folder, taskName)));
            Assert.IsFalse(entries.Any(x => x.ParentLongName.Contains(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase)));
        }

        [TestMethod]
        public void StillExists_IsFalseForDeletedTask_WhenAnotherFolderHasTaskWithSameName()
        {
            using var firstFolder = new TemporaryTaskFolder();
            using var secondFolder = new TemporaryTaskFolder();
            var taskName = firstFolder.AddTask();
            secondFolder.AddTask(taskName);
            var deletedEntry = FindEntry(firstFolder, taskName);
            var keptEntry = FindEntry(secondFolder, taskName);

            deletedEntry.Delete();

            Assert.IsFalse(deletedEntry.StillExists());
            Assert.IsTrue(keptEntry.StillExists());
        }

        [TestMethod]
        public void CreateBackup_KeepsBothTasks_WhenTwoFoldersHaveTaskWithSameName()
        {
            using var firstFolder = new TemporaryTaskFolder();
            using var secondFolder = new TemporaryTaskFolder();
            var taskName = firstFolder.AddTask();
            secondFolder.AddTask(taskName);
            var backupDirectory = Directory.CreateTempSubdirectory("BCU-test-");

            try
            {
                FindEntry(firstFolder, taskName).CreateBackup(backupDirectory.FullName);
                FindEntry(secondFolder, taskName).CreateBackup(backupDirectory.FullName);

                var backups = backupDirectory.GetFiles().Select(x => File.ReadAllText(x.FullName)).ToList();
                Assert.AreEqual(2, backups.Count);
                Assert.IsTrue(backups.Any(x => x.Contains(firstFolder.ExecutablePath, StringComparison.OrdinalIgnoreCase)));
                Assert.IsTrue(backups.Any(x => x.Contains(secondFolder.ExecutablePath, StringComparison.OrdinalIgnoreCase)));
            }
            finally
            {
                backupDirectory.Delete(true);
            }
        }

        private static TaskEntry FindEntry(TemporaryTaskFolder folder, string taskName)
        {
            return TaskEntryFactory.GetTaskStartupEntries().FirstOrDefault(x => IsEntryOf(x, folder, taskName));
        }

        private static bool IsEntryOf(TaskEntry entry, TemporaryTaskFolder folder, string taskName)
        {
            return entry.ParentLongName.EndsWith(folder.FolderPath + @"\" + taskName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Task Scheduler folder under the root that is deleted together with its tasks when disposed.
        /// The tasks are disabled and have no triggers, so they never run.
        /// </summary>
        private sealed class TemporaryTaskFolder : IDisposable
        {
            private readonly TaskFolder _folder;

            public TemporaryTaskFolder()
            {
                var name = "BCU-test-" + Guid.NewGuid().ToString("N");
                _folder = TaskService.Instance.RootFolder.CreateFolder(name);
                FolderPath = _folder.Path;
                ExecutablePath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), name, "app.exe");
            }

            public string FolderPath { get; }
            public string ExecutablePath { get; }

            public string AddTask(string name = null)
            {
                name ??= "BCU test task " + Guid.NewGuid().ToString("N");

                using var definition = TaskService.Instance.NewTask();
                definition.Settings.Enabled = false;
                definition.Principal.LogonType = TaskLogonType.InteractiveToken;
                definition.Actions.Add(new ExecAction(ExecutablePath));
                _folder.RegisterTaskDefinition(name, definition);

                return name;
            }

            public void Dispose()
            {
                foreach (var task in _folder.Tasks.ToList())
                    _folder.DeleteTask(task.Name, false);
                _folder.Dispose();

                TaskService.Instance.RootFolder.DeleteFolder(FolderPath.TrimStart('\\'), false);
            }
        }
    }
}
