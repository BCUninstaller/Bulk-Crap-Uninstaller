/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Klocman.Tools;
using Microsoft.Win32.TaskScheduler;

namespace UninstallTools.Startup.Task
{
    public static class TaskEntryFactory
    {
        /// <summary>
        /// Tasks of Windows itself. There are hundreds of them and none belong to installed applications.
        /// </summary>
        private const string WindowsTaskFolderPath = @"\Microsoft\Windows";

        public static IEnumerable<TaskEntry> GetTaskStartupEntries()
        {
            TaskFolder rootFolder;
            try { rootFolder = TaskService.Instance.RootFolder; }
            catch { yield break; }

            foreach (var task in GetTasks(rootFolder))
            {
                XNamespace xmlNamespace;
                XElement actionRoot;

                try
                {
                    var rootElement = XDocument.Parse(task.Xml).Root;
                    xmlNamespace = rootElement?.Name.Namespace ?? XNamespace.None;
                    actionRoot = rootElement?.Element(xmlNamespace + "Actions");
                }
                catch
                {
                    continue;
                }

                if (actionRoot == null || actionRoot.IsEmpty || xmlNamespace == XNamespace.None) continue;

                foreach (var actionElement in actionRoot.Elements())
                {
                    var command = actionElement.Element(xmlNamespace + "Command");

                    if (string.IsNullOrEmpty(command?.Value)) continue;

                    var arguments = actionElement.Element(xmlNamespace + "Arguments");
                    var cmdCommand = new ProcessStartCommand(command.Value, arguments?.Value ?? string.Empty);

                    yield return new TaskEntry(task.Name, cmdCommand.ToCommandLine(), cmdCommand.FileName, task);
                }
            }
        }

        /// <summary>
        /// Tasks in the folder and all of its subfolders, except Windows' own tasks.
        /// Folders that can't be read are skipped.
        /// </summary>
        private static IEnumerable<Microsoft.Win32.TaskScheduler.Task> GetTasks(TaskFolder folder)
        {
            if (string.Equals(folder.Path, WindowsTaskFolderPath, StringComparison.OrdinalIgnoreCase))
                yield break;

            TaskCollection tasks;
            TaskFolderCollection subFolders;
            try
            {
                tasks = folder.Tasks;
                subFolders = folder.SubFolders;
            }
            catch
            {
                yield break;
            }

            foreach (var task in tasks)
                yield return task;

            foreach (var subFolder in subFolders)
            {
                foreach (var task in GetTasks(subFolder))
                    yield return task;
            }
        }
    }
}