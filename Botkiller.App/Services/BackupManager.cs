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
        private const int RestorePointVerificationAttempts = 20;
        private const int RestorePointVerificationDelayMilliseconds = 1000;
        private const int DefaultRestorePointCreationFrequencyMinutes = 24 * 60;
        private const string SystemRestoreRegistryPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
        private const string RestorePointCreationFrequencyValueName = "SystemRestorePointCreationFrequency";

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
            progress?.Report(new ScanProgressInfo { Stage = "Backup", Message = "Bereite Sicherung vor", Percent = 0 });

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

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new ScanProgressInfo { Stage = "Backup", Message = "Erstelle Wiederherstellungspunkt", Percent = 2 });
            Directory.CreateDirectory(manifest.BackupDirectory);
            manifest.RestorePointResult = TryCreateRestorePoint("Botkiller Pre-Change Snapshot");
            LogRestorePointResult(manifest.RestorePointResult);

            var allAutoruns = autorunItems == null ? new List<AutorunItem>() : autorunItems.ToList();
            var allServices = serviceItems == null ? new List<ServiceScanResult>() : serviceItems.ToList();
            var total = allAutoruns.Count + allServices.Count + 2;
            var processed = 1;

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

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new ScanProgressInfo { Stage = "Backup", Message = "Schreibe Sicherungsmanifest", Percent = CalculatePercent(++processed, total) });
            SaveManifest(manifest);
            progress?.Report(new ScanProgressInfo { Stage = "Backup", Message = "Sicherung abgeschlossen", Percent = 100 });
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
                    if (!string.IsNullOrWhiteSpace(item.OriginalFilePath) && PathHelper.SafeFileExists(item.OriginalFilePath))
                    {
                        var backupPath = Path.Combine(manifest.BackupDirectory, "Files", Guid.NewGuid().ToString("N") + "-" + PathHelper.SafeGetFileName(item.OriginalFilePath));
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
            if (string.IsNullOrWhiteSpace(entry.BackupPath) || !PathHelper.SafeFileExists(entry.BackupPath) || string.IsNullOrWhiteSpace(entry.OriginalPath))
            {
                return;
            }

            var originalDirectory = Path.GetDirectoryName(entry.OriginalPath);
            if (!string.IsNullOrWhiteSpace(originalDirectory))
            {
                Directory.CreateDirectory(originalDirectory);
            }

            if (PathHelper.SafeFileExists(entry.OriginalPath))
            {
                var conflictPath = entry.OriginalPath + ".conflict-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                File.Move(entry.OriginalPath, conflictPath);
                logService.Warn(string.Format(CultureInfo.InvariantCulture, "Beim Restore existierte bereits {0}. Die vorhandene Datei wurde nach {1} verschoben.", entry.OriginalPath, conflictPath));
            }

            File.Copy(entry.BackupPath, entry.OriginalPath, true);
        }

        private void RestoreTask(BackupEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(entry.ScheduledTaskXmlPath) && PathHelper.SafeFileExists(entry.ScheduledTaskXmlPath))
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
                var requestStartedUtc = DateTime.UtcNow;
                var previousMaxSequenceNumber = GetRestorePoints().Select(item => item.SequenceNumber).DefaultIfEmpty(-1).Max();

                using (TemporarilyDisableRestorePointFrequencyLimit())
                using (var systemRestore = new ManagementClass("\\\\.\\root\\default", "SystemRestore", null))
                using (var inputParameters = systemRestore.GetMethodParameters("CreateRestorePoint"))
                {
                    if (inputParameters == null)
                    {
                        return "Systemwiederherstellungspunkt nicht verfügbar: CreateRestorePoint-Parameter konnten nicht gelesen werden.";
                    }

                    inputParameters["Description"] = description;
                    inputParameters["RestorePointType"] = 12;
                    inputParameters["EventType"] = 100;

                    using (var outputParameters = systemRestore.InvokeMethod("CreateRestorePoint", inputParameters, null))
                    {
                        var returnValue = outputParameters != null && outputParameters.Properties["ReturnValue"] != null
                            ? Convert.ToInt32(outputParameters.Properties["ReturnValue"].Value, CultureInfo.InvariantCulture)
                            : -1;

                        if (returnValue != 0)
                        {
                            return "Systemwiederherstellungspunkt nicht erstellt. Rückgabecode: " + returnValue.ToString(CultureInfo.InvariantCulture);
                        }

                        var restorePoint = WaitForRestorePoint(description, requestStartedUtc, previousMaxSequenceNumber);
                        if (restorePoint != null)
                        {
                            return string.Format(CultureInfo.InvariantCulture, "Systemwiederherstellungspunkt erstellt. Sequenz: {0}.", restorePoint.SequenceNumber);
                        }

                        var reusableRestorePoint = FindReusableRestorePoint(requestStartedUtc, previousMaxSequenceNumber);
                        if (reusableRestorePoint != null)
                        {
                            return string.Format(CultureInfo.InvariantCulture, "Systemwiederherstellungspunkt verfügbar. Sequenz: {0}. Windows hat wegen Frequenzlimit keinen neuen Punkt angelegt.", reusableRestorePoint.SequenceNumber);
                        }

                        return "Systemwiederherstellungspunkt von Windows angenommen, aber nicht nachweisbar. " + BuildRestorePointVerificationHint();
                    }
                }
            }
            catch (Exception ex)
            {
                logService.Warn("Systemwiederherstellungspunkt konnte nicht erstellt werden: " + ex.Message);
                return "Systemwiederherstellungspunkt nicht verfügbar: " + ex.Message;
            }
        }

        private void LogRestorePointResult(string restorePointResult)
        {
            if (string.IsNullOrWhiteSpace(restorePointResult))
            {
                return;
            }

            if (IsRestorePointSuccess(restorePointResult))
            {
                logService.Info(restorePointResult);
                return;
            }

            logService.Warn(restorePointResult);
        }

        private RestorePointInfo WaitForRestorePoint(string description, DateTime requestStartedUtc, int previousMaxSequenceNumber)
        {
            for (var attempt = 0; attempt < RestorePointVerificationAttempts; attempt++)
            {
                var candidates = GetRestorePoints()
                    .Where(item => item.SequenceNumber > previousMaxSequenceNumber || (item.CreatedUtc.HasValue && item.CreatedUtc.Value >= requestStartedUtc.AddMinutes(-1)))
                    .OrderByDescending(item => item.SequenceNumber)
                    .ToList();

                var exactMatch = candidates.FirstOrDefault(item => string.Equals(item.Description, description, StringComparison.OrdinalIgnoreCase));
                if (exactMatch != null)
                {
                    return exactMatch;
                }

                if (candidates.Any())
                {
                    return candidates.First();
                }

                if (attempt + 1 < RestorePointVerificationAttempts)
                {
                    Thread.Sleep(RestorePointVerificationDelayMilliseconds);
                }
            }

            return null;
        }

        private RestorePointInfo FindReusableRestorePoint(DateTime requestStartedUtc, int previousMaxSequenceNumber)
        {
            if (previousMaxSequenceNumber < 0)
            {
                return null;
            }

            var frequencyLimitMinutes = GetRestorePointCreationFrequencyMinutes();
            if (frequencyLimitMinutes <= 0)
            {
                return null;
            }

            var latestRestorePoint = GetRestorePoints()
                .OrderByDescending(item => item.SequenceNumber)
                .FirstOrDefault();

            if (latestRestorePoint == null || latestRestorePoint.SequenceNumber != previousMaxSequenceNumber || !latestRestorePoint.CreatedUtc.HasValue)
            {
                return null;
            }

            if (latestRestorePoint.CreatedUtc.Value < requestStartedUtc.AddMinutes(-frequencyLimitMinutes))
            {
                return null;
            }

            return latestRestorePoint;
        }

        private IList<RestorePointInfo> GetRestorePoints()
        {
            var restorePoints = new List<RestorePointInfo>();

            using (var searcher = new ManagementObjectSearcher("\\\\.\\root\\default", "SELECT SequenceNumber, Description, CreationTime FROM SystemRestore"))
            using (var collection = searcher.Get())
            {
                foreach (ManagementObject restorePoint in collection)
                {
                    using (restorePoint)
                    {
                        restorePoints.Add(new RestorePointInfo
                        {
                            SequenceNumber = Convert.ToInt32(restorePoint["SequenceNumber"], CultureInfo.InvariantCulture),
                            Description = Convert.ToString(restorePoint["Description"], CultureInfo.InvariantCulture) ?? string.Empty,
                            CreatedUtc = ParseRestorePointTime(Convert.ToString(restorePoint["CreationTime"], CultureInfo.InvariantCulture))
                        });
                    }
                }
            }

            return restorePoints;
        }

        private static bool IsRestorePointSuccess(string restorePointResult)
        {
            return !string.IsNullOrWhiteSpace(restorePointResult)
                && (restorePointResult.StartsWith("Systemwiederherstellungspunkt erstellt", StringComparison.OrdinalIgnoreCase)
                    || restorePointResult.StartsWith("Systemwiederherstellungspunkt verfügbar", StringComparison.OrdinalIgnoreCase));
        }

        private static int GetRestorePointCreationFrequencyMinutes()
        {
            using (var key = Registry.LocalMachine.OpenSubKey(SystemRestoreRegistryPath))
            {
                if (TryReadRegistryDword(key, RestorePointCreationFrequencyValueName, out var restorePointFrequency))
                {
                    return Math.Max(restorePointFrequency, 0);
                }
            }

            return DefaultRestorePointCreationFrequencyMinutes;
        }

        private static string BuildRestorePointVerificationHint()
        {
            var hints = new List<string>();

            using (var key = Registry.LocalMachine.OpenSubKey(SystemRestoreRegistryPath))
            {
                if (TryReadRegistryDword(key, "DisableSR", out var disableSystemRestore) && disableSystemRestore != 0)
                {
                    hints.Add("Systemwiederherstellung ist per Registry deaktiviert.");
                }

                if (TryReadRegistryDword(key, RestorePointCreationFrequencyValueName, out var restorePointFrequency) && restorePointFrequency > 0)
                {
                    hints.Add("Windows-Frequenzlimit für Wiederherstellungspunkte: " + restorePointFrequency.ToString(CultureInfo.InvariantCulture) + " Minute(n).");
                }
            }

            if (!hints.Any())
            {
                hints.Add("Häufige Ursachen sind deaktivierter Computerschutz oder das Windows-Frequenzlimit für Wiederherstellungspunkte.");
            }

            return string.Join(" ", hints);
        }

        private static bool TryReadRegistryDword(RegistryKey key, string valueName, out int value)
        {
            value = 0;
            if (key == null)
            {
                return false;
            }

            try
            {
                var rawValue = key.GetValue(valueName, null);
                if (rawValue == null)
                {
                    return false;
                }

                value = Convert.ToInt32(rawValue, CultureInfo.InvariantCulture);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static DateTime? ParseRestorePointTime(string rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                return null;
            }

            try
            {
                return ManagementDateTimeConverter.ToDateTime(rawValue).ToUniversalTime();
            }
            catch
            {
                return null;
            }
        }

        private IDisposable TemporarilyDisableRestorePointFrequencyLimit()
        {
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(SystemRestoreRegistryPath, true))
                {
                    if (key == null)
                    {
                        return NoOpDisposable.Instance;
                    }

                    var rawValue = key.GetValue(RestorePointCreationFrequencyValueName, null);
                    if (rawValue == null)
                    {
                        key.SetValue(RestorePointCreationFrequencyValueName, 0, RegistryValueKind.DWord);
                        logService.Info("Windows-Frequenzlimit für Wiederherstellungspunkte wurde temporär deaktiviert.");
                        return new RestorePointFrequencyScope(logService, false, 0);
                    }

                    var originalValue = Convert.ToInt32(rawValue, CultureInfo.InvariantCulture);
                    if (originalValue <= 0)
                    {
                        return NoOpDisposable.Instance;
                    }

                    key.SetValue(RestorePointCreationFrequencyValueName, 0, RegistryValueKind.DWord);
                    logService.Info("Windows-Frequenzlimit für Wiederherstellungspunkte wurde temporär deaktiviert.");
                    return new RestorePointFrequencyScope(logService, true, originalValue);
                }
            }
            catch (Exception ex)
            {
                logService.Warn("Windows-Frequenzlimit für Wiederherstellungspunkte konnte nicht temporär deaktiviert werden: " + ex.Message);
                return NoOpDisposable.Instance;
            }
        }

        private sealed class RestorePointInfo
        {
            public int SequenceNumber { get; set; }

            public string Description { get; set; }

            public DateTime? CreatedUtc { get; set; }
        }

        private sealed class RestorePointFrequencyScope : IDisposable
        {
            private readonly LogService logService;
            private readonly bool hadOriginalValue;
            private readonly int originalValue;
            private bool disposed;

            public RestorePointFrequencyScope(LogService logService, bool hadOriginalValue, int originalValue)
            {
                this.logService = logService;
                this.hadOriginalValue = hadOriginalValue;
                this.originalValue = originalValue;
            }

            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;

                try
                {
                    using (var key = Registry.LocalMachine.OpenSubKey(SystemRestoreRegistryPath, true))
                    {
                        if (key == null)
                        {
                            return;
                        }

                        if (hadOriginalValue)
                        {
                            key.SetValue(RestorePointCreationFrequencyValueName, originalValue, RegistryValueKind.DWord);
                        }
                        else
                        {
                            key.DeleteValue(RestorePointCreationFrequencyValueName, false);
                        }
                    }

                    logService.Info("Windows-Frequenzlimit für Wiederherstellungspunkte wurde wiederhergestellt.");
                }
                catch (Exception ex)
                {
                    logService.Warn("Windows-Frequenzlimit für Wiederherstellungspunkte konnte nicht zurückgesetzt werden: " + ex.Message);
                }
            }
        }

        private sealed class NoOpDisposable : IDisposable
        {
            public static readonly NoOpDisposable Instance = new NoOpDisposable();

            private NoOpDisposable()
            {
            }

            public void Dispose()
            {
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
