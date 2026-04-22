using Botkiller.App.Helpers;
using Botkiller.App.Models;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace Botkiller.App.Services
{
    public sealed class BackupManager
    {
        private readonly RegistryHelper registryHelper;
        private readonly TaskSchedulerHelper taskSchedulerHelper;
        private readonly ServiceControllerFacade serviceControllerFacade;
        private readonly LogService logService;

        public BackupManager(RegistryHelper registryHelper, TaskSchedulerHelper taskSchedulerHelper, ServiceControllerFacade serviceControllerFacade, LogService logService)
        {
            this.registryHelper = registryHelper;
            this.taskSchedulerHelper = taskSchedulerHelper;
            this.serviceControllerFacade = serviceControllerFacade;
            this.logService = logService;
        }

        public BackupManifest CaptureSnapshot(IEnumerable<AutorunItem> autorunItems, IEnumerable<ServiceScanResult> serviceItems, bool dryRun, IProgress<ScanProgressInfo> progress, CancellationToken cancellationToken)
        {
            var manifest = new BackupManifest
            {
                ManifestVersion = "1.0",
                CreatedUtc = DateTime.UtcNow,
                MachineName = Environment.MachineName,
                OsVersion = Environment.OSVersion.VersionString,
                ToolVersion = typeof(BackupManager).Assembly.GetName().Version.ToString(),
                DryRun = dryRun,
                BackupDirectory = CreateBackupDirectory()
            };

            Directory.CreateDirectory(manifest.BackupDirectory);
            manifest.RestorePointResult = TryCreateRestorePoint("Botkiller Pre-Change Snapshot");

            var allAutoruns = autorunItems == null ? new List<AutorunItem>() : autorunItems.ToList();
            var allServices = serviceItems == null ? new List<ServiceScanResult>() : serviceItems.ToList();
            var total = allAutoruns.Count + allServices.Count;
            var processed = 0;

            foreach (var item in allAutoruns)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new ScanProgressInfo { Stage = "Backup", Message = "Sichere " + item.Name, Percent = CalculatePercent(++processed, total) });
                CaptureAutorunSnapshot(manifest, item);
            }

            foreach (var service in allServices)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new ScanProgressInfo { Stage = "Backup", Message = "Sichere Dienst " + service.ServiceName, Percent = CalculatePercent(++processed, total) });
                CaptureServiceSnapshot(manifest, service);
            }

            SaveManifest(manifest);
            return manifest;
        }

        public string SaveManifest(BackupManifest manifest)
        {
            var manifestPath = Path.Combine(manifest.BackupDirectory, "backup-manifest.json");
            using (var stream = File.Create(manifestPath))
            {
                var serializer = new DataContractJsonSerializer(typeof(BackupManifest));
                serializer.WriteObject(stream, manifest);
            }

            return manifestPath;
        }

        public BackupManifest LoadManifest(string manifestPath)
        {
            using (var stream = File.OpenRead(manifestPath))
            {
                var serializer = new DataContractJsonSerializer(typeof(BackupManifest));
                return (BackupManifest)serializer.ReadObject(stream);
            }
        }

        public void RestoreFromManifest(string manifestPath, IProgress<ScanProgressInfo> progress, CancellationToken cancellationToken)
        {
            var manifest = LoadManifest(manifestPath);
            var total = manifest.Entries.Count;
            var processed = 0;

            foreach (var entry in manifest.Entries.AsEnumerable().Reverse())
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new ScanProgressInfo { Stage = "Restore", Message = "Wiederherstellung: " + entry.Description, Percent = CalculatePercent(++processed, total) });

                switch (entry.EntryType)
                {
                    case BackupEntryType.RegistryValue:
                    case BackupEntryType.RegistryMultiStringValue:
                        RestoreRegistryValue(entry);
                        break;
                    case BackupEntryType.RegistryKeyTree:
                        RestoreRegistryKeyTree(entry);
                        break;
                    case BackupEntryType.FileMove:
                        RestoreFile(entry);
                        break;
                    case BackupEntryType.ScheduledTask:
                        RestoreTask(entry);
                        break;
                    case BackupEntryType.ServiceConfiguration:
                        serviceControllerFacade.RestoreServiceStartMode(entry.ServiceName, entry.PreviousStartMode, entry.PreviousDelayedAutoStart);
                        break;
                }
            }
        }

        private void CaptureAutorunSnapshot(BackupManifest manifest, AutorunItem item)
        {
            if (item == null)
            {
                return;
            }

            switch (item.ItemType)
            {
                case AutorunItemType.RegistryValue:
                case AutorunItemType.RegistryMultiStringEntry:
                case AutorunItemType.StartupApprovedState:
                case AutorunItemType.AppxStartupTask:
                    if (item.RegistryLocation != null && !string.IsNullOrWhiteSpace(item.RegistryValueName))
                    {
                        CaptureRegistryValueSnapshot(manifest, item.Mechanism, item.Name, item.RegistryLocation, item.RegistryValueName);
                    }
                    break;
                case AutorunItemType.RegistrySubKey:
                    if (item.RegistryLocation != null)
                    {
                        CaptureRegistryKeySnapshot(manifest, item.Mechanism, item.Name, item.RegistryLocation);
                    }
                    break;
                case AutorunItemType.StartupFolderFile:
                    if (!string.IsNullOrWhiteSpace(item.OriginalFilePath) && File.Exists(item.OriginalFilePath))
                    {
                        var backupPath = Path.Combine(manifest.BackupDirectory, "Files", Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(item.OriginalFilePath));
                        Directory.CreateDirectory(Path.GetDirectoryName(backupPath));
                        File.Copy(item.OriginalFilePath, backupPath, true);
                        manifest.Entries.Add(new BackupEntry
                        {
                            EntryType = BackupEntryType.FileMove,
                            Mechanism = item.Mechanism,
                            Description = item.Name,
                            OriginalPath = item.OriginalFilePath,
                            BackupPath = backupPath
                        });
                    }
                    break;
                case AutorunItemType.ScheduledTask:
                    if (!string.IsNullOrWhiteSpace(item.ScheduledTaskPath))
                    {
                        var xml = taskSchedulerHelper.ExportTaskXml(item.ScheduledTaskPath);
                        var xmlPath = Path.Combine(manifest.BackupDirectory, "Tasks", Guid.NewGuid().ToString("N") + ".xml");
                        Directory.CreateDirectory(Path.GetDirectoryName(xmlPath));
                        File.WriteAllText(xmlPath, xml, Encoding.UTF8);
                        manifest.Entries.Add(new BackupEntry
                        {
                            EntryType = BackupEntryType.ScheduledTask,
                            Mechanism = item.Mechanism,
                            Description = item.Name,
                            ScheduledTaskPath = item.ScheduledTaskPath,
                            PreviousTaskEnabled = item.ScheduledTaskWasEnabled ?? true,
                            ScheduledTaskXmlPath = xmlPath
                        });
                    }
                    break;
                default:
                    manifest.Entries.Add(new BackupEntry
                    {
                        EntryType = BackupEntryType.Note,
                        Mechanism = item.Mechanism,
                        Description = item.Name,
                        Notes = "Für diesen Typ wird nur ein Bericht erzeugt; keine automatische Änderung." 
                    });
                    break;
            }
        }

        private void CaptureServiceSnapshot(BackupManifest manifest, ServiceScanResult service)
        {
            if (service == null || string.IsNullOrWhiteSpace(service.ServiceName))
            {
                return;
            }

            var live = serviceControllerFacade.GetConfiguration(service.ServiceName);
            manifest.Entries.Add(new BackupEntry
            {
                EntryType = BackupEntryType.ServiceConfiguration,
                Mechanism = service.Mechanism,
                Description = service.Name,
                ServiceName = service.ServiceName,
                PreviousStartMode = live.StartMode,
                PreviousDelayedAutoStart = live.IsDelayedAutoStart
            });
        }

        private void CaptureRegistryValueSnapshot(BackupManifest manifest, string mechanism, string description, RegistryLocation location, string valueName)
        {
            var value = registryHelper.GetValue(location, valueName, null);
            var kind = registryHelper.GetValueKind(location, valueName) ?? RegistryValueKind.String;
            manifest.Entries.Add(new BackupEntry
            {
                EntryType = kind == RegistryValueKind.MultiString ? BackupEntryType.RegistryMultiStringValue : BackupEntryType.RegistryValue,
                Mechanism = mechanism,
                Description = description,
                RegistryLocation = location,
                RegistryValueName = valueName,
                RegistryValueKind = kind.ToString(),
                SerializedValueData = registryHelper.SerializeValueData(value)
            });
        }

        private void CaptureRegistryKeySnapshot(BackupManifest manifest, string mechanism, string description, RegistryLocation location)
        {
            manifest.Entries.Add(new BackupEntry
            {
                EntryType = BackupEntryType.RegistryKeyTree,
                Mechanism = mechanism,
                Description = description,
                RegistryLocation = location,
                RegistryKeySnapshot = BuildRegistryKeySnapshot(location)
            });
        }

        private RegistryKeyBackupSnapshot BuildRegistryKeySnapshot(RegistryLocation location)
        {
            var snapshot = new RegistryKeyBackupSnapshot
            {
                Location = location
            };

            foreach (var value in registryHelper.EnumerateValues(location))
            {
                snapshot.Values.Add(new RegistryValueBackupSnapshot
                {
                    ValueName = value.ValueName,
                    ValueKind = value.ValueKind.ToString(),
                    SerializedValueData = registryHelper.SerializeValueData(value.ValueData)
                });
            }

            foreach (var subKey in registryHelper.GetSubKeyNames(location))
            {
                snapshot.SubKeys.Add(BuildRegistryKeySnapshot(new RegistryLocation
                {
                    Hive = location.Hive,
                    View = location.View,
                    Path = location.Path + "\\" + subKey
                }));
            }

            return snapshot;
        }

        private void RestoreRegistryValue(BackupEntry entry)
        {
            var kind = ParseRegistryValueKind(entry.RegistryValueKind);
            var value = registryHelper.DeserializeValueData(entry.SerializedValueData, entry.RegistryValueKind);
            registryHelper.SetValue(entry.RegistryLocation, entry.RegistryValueName, value, kind);
        }

        private void RestoreRegistryKeyTree(BackupEntry entry)
        {
            if (entry == null || entry.RegistryKeySnapshot == null || entry.RegistryKeySnapshot.Location == null)
            {
                return;
            }

            registryHelper.DeleteKeyTree(entry.RegistryKeySnapshot.Location);
            RestoreRegistryKeySnapshot(entry.RegistryKeySnapshot);
        }

        private void RestoreRegistryKeySnapshot(RegistryKeyBackupSnapshot snapshot)
        {
            if (snapshot == null || snapshot.Location == null)
            {
                return;
            }

            using (registryHelper.CreateKey(snapshot.Location))
            {
            }

            foreach (var value in snapshot.Values)
            {
                var kind = ParseRegistryValueKind(value.ValueKind);
                var data = registryHelper.DeserializeValueData(value.SerializedValueData, value.ValueKind);
                registryHelper.SetValue(snapshot.Location, value.ValueName, data, kind);
            }

            foreach (var subKey in snapshot.SubKeys)
            {
                RestoreRegistryKeySnapshot(subKey);
            }
        }

        private void RestoreFile(BackupEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry.BackupPath) || !File.Exists(entry.BackupPath) || string.IsNullOrWhiteSpace(entry.OriginalPath))
            {
                return;
            }

            var originalDirectory = Path.GetDirectoryName(entry.OriginalPath);
            if (!string.IsNullOrWhiteSpace(originalDirectory))
            {
                Directory.CreateDirectory(originalDirectory);
            }

            if (File.Exists(entry.OriginalPath))
            {
                var conflictPath = entry.OriginalPath + ".conflict-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                File.Move(entry.OriginalPath, conflictPath);
                logService.Warn(string.Format(CultureInfo.InvariantCulture, "Beim Restore existierte bereits {0}. Die vorhandene Datei wurde nach {1} verschoben.", entry.OriginalPath, conflictPath));
            }

            File.Copy(entry.BackupPath, entry.OriginalPath, true);
        }

        private void RestoreTask(BackupEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(entry.ScheduledTaskXmlPath) && File.Exists(entry.ScheduledTaskXmlPath))
            {
                var xml = File.ReadAllText(entry.ScheduledTaskXmlPath, Encoding.UTF8);
                taskSchedulerHelper.RegisterTaskFromXml(entry.ScheduledTaskPath, xml);
            }

            taskSchedulerHelper.SetTaskEnabled(entry.ScheduledTaskPath, entry.PreviousTaskEnabled);
        }

        private string CreateBackupDirectory()
        {
            var baseDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Botkiller", "Backups");
            Directory.CreateDirectory(baseDirectory);
            return Path.Combine(baseDirectory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        }

        private string TryCreateRestorePoint(string description)
        {
            try
            {
                using (var systemRestore = new ManagementClass("\\\\.\\root\\default", "SystemRestore", null))
                using (var inputParameters = systemRestore.GetMethodParameters("CreateRestorePoint"))
                {
                    inputParameters["Description"] = description;
                    inputParameters["RestorePointType"] = 12;
                    inputParameters["EventType"] = 100;

                    using (var outputParameters = systemRestore.InvokeMethod("CreateRestorePoint", inputParameters, null))
                    {
                        var returnValue = outputParameters != null && outputParameters.Properties["ReturnValue"] != null
                            ? Convert.ToInt32(outputParameters.Properties["ReturnValue"].Value, CultureInfo.InvariantCulture)
                            : -1;

                        return returnValue == 0 ? "Systemwiederherstellungspunkt erstellt." : "Systemwiederherstellungspunkt nicht erstellt. Rückgabecode: " + returnValue.ToString(CultureInfo.InvariantCulture);
                    }
                }
            }
            catch (Exception ex)
            {
                logService.Warn("Systemwiederherstellungspunkt konnte nicht erstellt werden: " + ex.Message);
                return "Systemwiederherstellungspunkt nicht verfügbar: " + ex.Message;
            }
        }

        private static RegistryValueKind ParseRegistryValueKind(string valueKind)
        {
            if (Enum.TryParse(valueKind, true, out RegistryValueKind kind))
            {
                return kind;
            }

            return RegistryValueKind.String;
        }

        private static int CalculatePercent(int processed, int total)
        {
            if (total <= 0)
            {
                return 0;
            }

            return (int)Math.Min(100, Math.Round((double)processed * 100.0 / total, MidpointRounding.AwayFromZero));
        }
    }
}