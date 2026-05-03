using Botkiller.App.Helpers;
using Botkiller.App.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Botkiller.App.Services
{
    public sealed class TaskSchedulerHelper
    {
        private readonly LogService logService;

        public TaskSchedulerHelper(LogService logService)
        {
            this.logService = logService;
        }

        public IList<ScheduledTaskInfo> EnumerateTasks(bool includeHidden)
        {
            var result = new List<ScheduledTaskInfo>();

            try
            {
                dynamic service = CreateService();
                dynamic rootFolder = service.GetFolder("\\");
                WalkFolder(rootFolder, result, includeHidden);
            }
            catch (Exception ex)
            {
                logService.Warn("Task-Scheduler-Enumeration fehlgeschlagen: " + ex.Message);
            }

            return result;
        }

        public string ExportTaskXml(string taskPath)
        {
            try
            {
                dynamic service = CreateService();
                dynamic task = service.GetFolder(GetTaskFolder(taskPath)).GetTask(GetTaskName(taskPath));
                return Convert.ToString(task.Xml, CultureInfo.InvariantCulture) ?? string.Empty;
            }
            catch (Exception ex)
            {
                logService.Warn(string.Format("Task-Export fehlgeschlagen für {0}: {1}", taskPath, ex.Message));
                return string.Empty;
            }
        }

        public void SetTaskEnabled(string taskPath, bool enabled)
        {
            dynamic service = CreateService();
            dynamic folder = service.GetFolder(GetTaskFolder(taskPath));
            dynamic task = folder.GetTask(GetTaskName(taskPath));
            try
            {
                task.Enabled = enabled;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Task konnte nicht " + (enabled ? "aktiviert" : "deaktiviert") + " werden: " + GetTaskName(taskPath), ex);
            }
        }

        public void DeleteTask(string taskPath)
        {
            dynamic service = CreateService();
            dynamic folder = service.GetFolder(GetTaskFolder(taskPath));
            try
            {
                folder.DeleteTask(GetTaskName(taskPath), 0);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Task konnte nicht gelöscht werden: " + GetTaskName(taskPath), ex);
            }
        }

        public bool DeleteTaskOrDisable(string taskPath)
        {
            dynamic service = CreateService();
            dynamic folder = service.GetFolder(GetTaskFolder(taskPath));
            var taskName = GetTaskName(taskPath);

            try
            {
                folder.DeleteTask(taskName, 0);
                return true;
            }
            catch (Exception deleteException)
            {
                try
                {
                    dynamic task = folder.GetTask(taskName);
                    task.Enabled = false;
                    logService.Warn(string.Format("Task-Löschung blockiert, Aufgabe wurde stattdessen deaktiviert: {0} ({1})", taskPath, deleteException.Message));
                    return false;
                }
                catch (Exception disableException)
                {
                    throw new InvalidOperationException("Task konnte weder gelöscht noch deaktiviert werden: " + taskName, new AggregateException(deleteException, disableException));
                }
            }
        }

        public void RegisterTaskFromXml(string taskPath, string xml)
        {
            dynamic service = CreateService();
            dynamic folder = service.GetFolder(GetTaskFolder(taskPath));
            folder.RegisterTask(GetTaskName(taskPath), xml, 6, null, null, 0, null);
        }

        private dynamic CreateService()
        {
            var type = Type.GetTypeFromProgID("Schedule.Service", true);
            dynamic service = Activator.CreateInstance(type);
            service.Connect();
            return service;
        }

        private void WalkFolder(dynamic folder, IList<ScheduledTaskInfo> results, bool includeHidden)
        {
            foreach (dynamic task in folder.GetTasks(includeHidden ? 1 : 0))
            {
                var info = new ScheduledTaskInfo
                {
                    Name = Convert.ToString(task.Name, CultureInfo.InvariantCulture),
                    Path = Convert.ToString(task.Path, CultureInfo.InvariantCulture),
                    Enabled = Convert.ToBoolean(task.Enabled, CultureInfo.InvariantCulture),
                    Hidden = Convert.ToBoolean(task.Definition.Settings.Hidden, CultureInfo.InvariantCulture),
                    State = Convert.ToString(task.State, CultureInfo.InvariantCulture),
                    Author = Convert.ToString(task.Definition.RegistrationInfo.Author, CultureInfo.InvariantCulture),
                    Description = Convert.ToString(task.Definition.RegistrationInfo.Description, CultureInfo.InvariantCulture),
                    UserContext = Convert.ToString(task.Definition.Principal.UserId, CultureInfo.InvariantCulture),
                    ActionSummary = SummarizeActions(task.Definition.Actions),
                    Xml = Convert.ToString(task.Xml, CultureInfo.InvariantCulture)
                };

                foreach (dynamic trigger in task.Definition.Triggers)
                {
                    info.TriggerKinds.Add(MapTriggerType(Convert.ToInt32(trigger.Type, CultureInfo.InvariantCulture)));
                }

                results.Add(info);
            }

            foreach (dynamic subFolder in folder.GetFolders(0))
            {
                WalkFolder(subFolder, results, includeHidden);
            }
        }

        private static string SummarizeActions(dynamic actions)
        {
            var entries = new List<string>();
            foreach (dynamic action in actions)
            {
                var actionType = Convert.ToInt32(action.Type, CultureInfo.InvariantCulture);
                switch (actionType)
                {
                    case 0:
                        entries.Add(string.Format("Exec: {0} {1}", Convert.ToString(action.Path, CultureInfo.InvariantCulture), Convert.ToString(action.Arguments, CultureInfo.InvariantCulture)).Trim());
                        break;
                    case 5:
                        entries.Add("ComHandler: " + Convert.ToString(action.ClassId, CultureInfo.InvariantCulture));
                        break;
                    default:
                        entries.Add("ActionType=" + actionType.ToString(CultureInfo.InvariantCulture));
                        break;
                }
            }

            return string.Join(" | ", entries.Where(staticEntry => !string.IsNullOrWhiteSpace(staticEntry)));
        }

        private static string MapTriggerType(int type)
        {
            switch (type)
            {
                case 8:
                    return "Boot";
                case 9:
                    return "Logon";
                case 11:
                    return "Session";
                case 7:
                    return "Registration";
                case 6:
                    return "Idle";
                case 0:
                    return "Event";
                default:
                    return "Other";
            }
        }

        private static string GetTaskFolder(string fullPath)
        {
            var normalized = string.IsNullOrWhiteSpace(fullPath) ? "\\" : fullPath.Trim();
            var index = normalized.LastIndexOf('\\');
            if (index <= 0)
            {
                return "\\";
            }

            return normalized.Substring(0, index);
        }

        private static string GetTaskName(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath))
            {
                return string.Empty;
            }

            return PathHelper.SafeGetFileName(fullPath.TrimEnd('\\'));
        }
    }
}
