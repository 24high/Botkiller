using Botkiller.App.Helpers;
using Botkiller.App.Models;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Botkiller.App.Services
{
    public sealed class AutorunRemover
    {
        private readonly RegistryHelper registryHelper;
        private readonly TaskSchedulerHelper taskSchedulerHelper;
        private readonly LogService logService;

        public AutorunRemover(RegistryHelper registryHelper, TaskSchedulerHelper taskSchedulerHelper, LogService logService)
        {
            this.registryHelper = registryHelper;
            this.taskSchedulerHelper = taskSchedulerHelper;
            this.logService = logService;
        }

        public Task ApplyAsync(IEnumerable<AutorunItem> items, ISet<AutorunItem> forcedItems, BackupManifest manifest, IProgress<ScanProgressInfo> progress, ICollection<string> cleanupErrors, CancellationToken cancellationToken)
        {
            return Task.Run(() => ApplyInternal(items ?? new List<AutorunItem>(), forcedItems ?? new HashSet<AutorunItem>(), manifest, progress, cleanupErrors, cancellationToken), cancellationToken);
        }

        private void ApplyInternal(IEnumerable<AutorunItem> items, ISet<AutorunItem> forcedItems, BackupManifest manifest, IProgress<ScanProgressInfo> progress, ICollection<string> cleanupErrors, CancellationToken cancellationToken)
        {
            var selected = items.Where(item => item != null).ToList();
            var total = selected.Count;
            var processed = 0;

            foreach (var item in selected)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new ScanProgressInfo { Stage = "Apply", Message = "Wende Änderung an: " + item.Name, Percent = total == 0 ? 0 : (int)((++processed * 100.0) / total) });

                var isForced = forcedItems.Contains(item);

                if (item.ChangeCapability != ChangeCapability.SafeApply && !isForced)
                {
                    item.Status = "Nur Bericht";
                    continue;
                }

                try
                {
                    switch (item.ItemType)
                    {
                        case AutorunItemType.RegistryValue:
                            ApplyRegistryValue(item, isForced);
                            break;
                        case AutorunItemType.RegistrySubKey:
                            ApplyRegistrySubKey(item, isForced);
                            break;
                        case AutorunItemType.RegistryMultiStringEntry:
                            ApplyRegistryMultiStringEntry(item, isForced);
                            break;
                        case AutorunItemType.StartupFolderFile:
                            ApplyStartupFolderMove(item, manifest, isForced);
                            break;
                        case AutorunItemType.ScheduledTask:
                            ApplyScheduledTask(item, isForced);
                            break;
                        case AutorunItemType.StartupApprovedState:
                        case AutorunItemType.AppxStartupTask:
                            ApplyStartupApproved(item, isForced);
                            break;
                        default:
                            item.Status = "Nicht automatisch geändert";
                            break;
                    }
                }
                catch (Exception ex)
                {
                    var errorMessage = BuildCleanupErrorMessage(item, ex);
                    item.Status = "Fehler: " + ex.Message;
                    cleanupErrors?.Add(errorMessage);
                    logService.Warn(errorMessage);
                }
            }
        }

        private void ApplyRegistryValue(AutorunItem item, bool isForced)
        {
            if (item.RegistryLocation == null || string.IsNullOrWhiteSpace(item.RegistryValueName))
            {
                item.Status = "Fehlende Registrypfade";
                return;
            }

            registryHelper.DeleteValue(item.RegistryLocation, item.RegistryValueName);
            item.Status = isForced ? "Erzwungen entfernt" : "Entfernt";
        }

        private void ApplyRegistrySubKey(AutorunItem item, bool isForced)
        {
            if (item.RegistryLocation == null)
            {
                item.Status = "Fehlende Registrypfade";
                return;
            }

            registryHelper.DeleteKeyTree(item.RegistryLocation);
            item.Status = isForced ? "Erzwungen entfernt" : "Entfernt";
        }

        private void ApplyRegistryMultiStringEntry(AutorunItem item, bool isForced)
        {
            if (item.RegistryLocation == null || string.IsNullOrWhiteSpace(item.RegistryValueName))
            {
                item.Status = "Fehlende Registrypfade";
                return;
            }

            var values = registryHelper.GetValue(item.RegistryLocation, item.RegistryValueName, null) as string[];
            if (values == null)
            {
                item.Status = "Mehrfachwert fehlt";
                return;
            }

            var removalTarget = string.IsNullOrWhiteSpace(item.SerializedValueData) ? item.TargetCommand : item.SerializedValueData;
            var updatedValues = values.Where(value => !string.Equals(value, removalTarget, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (updatedValues.Length == values.Length)
            {
                updatedValues = values.Where(value => !string.Equals((value ?? string.Empty).Trim(), (removalTarget ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
            }

            if (updatedValues.Length == values.Length)
            {
                item.Status = "Mehrfachwert-Eintrag nicht gefunden";
                return;
            }

            registryHelper.SetMultiStringValue(item.RegistryLocation, item.RegistryValueName, updatedValues);
            item.Status = isForced ? "Erzwungen entfernt" : "Entfernt";
        }

        private void ApplyStartupFolderMove(AutorunItem item, BackupManifest manifest, bool isForced)
        {
            var entry = manifest == null ? null : manifest.Entries.FirstOrDefault(candidate => candidate.EntryType == BackupEntryType.FileMove && string.Equals(candidate.OriginalPath, item.OriginalFilePath, StringComparison.OrdinalIgnoreCase));
            if (entry == null)
            {
                throw new InvalidOperationException("Kein Backup-Eintrag für Startup-Datei vorhanden: " + item.OriginalFilePath);
            }

            if (PathHelper.SafeFileExists(item.OriginalFilePath))
            {
                try
                {
                    File.Delete(item.OriginalFilePath);
                }
                catch (Exception ex)
                {
                    throw new IOException("Fehler beim Löschen eines Eintrags: " + item.OriginalFilePath, ex);
                }
            }

            item.Status = isForced ? "Erzwungen in Quarantäne verschoben" : "In Quarantäne verschoben";
        }

        private void ApplyStartupApproved(AutorunItem item, bool isForced)
        {
            if (item.RegistryLocation == null || string.IsNullOrWhiteSpace(item.RegistryValueName))
            {
                item.Status = "Fehlende Registrypfade";
                return;
            }

            var raw = registryHelper.GetValue(item.RegistryLocation, item.RegistryValueName, null) as byte[];
            if (raw == null || raw.Length == 0)
            {
                item.Status = "Statuswert fehlt";
                return;
            }

            registryHelper.DeleteValue(item.RegistryLocation, item.RegistryValueName);
            item.Status = isForced ? "Erzwungen entfernt" : "Entfernt";
        }

        private void ApplyScheduledTask(AutorunItem item, bool isForced)
        {
            if (string.IsNullOrWhiteSpace(item.ScheduledTaskPath))
            {
                item.Status = "Fehlender Task-Pfad";
                return;
            }

            var deleted = taskSchedulerHelper.DeleteTaskOrDisable(item.ScheduledTaskPath);
            if (deleted)
            {
                item.Status = isForced ? "Erzwungen entfernt" : "Entfernt";
                return;
            }

            item.Status = isForced ? "Erzwungen deaktiviert" : "Deaktiviert";
        }

        private static string BuildCleanupErrorMessage(AutorunItem item, Exception ex)
        {
            var localization = LocalizationService.Instance;
            var itemName = item == null || string.IsNullOrWhiteSpace(item.Name)
                ? item == null ? localization["cleanup.error.unknownEntry"] : item.TargetCommand ?? item.SourcePath ?? item.OriginalFilePath ?? item.ScheduledTaskPath ?? item.RegistryValueName ?? localization["cleanup.error.unknownEntry"]
                : item.Name;

            var mechanism = item == null || string.IsNullOrWhiteSpace(item.Mechanism)
                ? string.Empty
                : " [" + item.Mechanism + "]";

            return localization.Format("cleanup.error.message", localization["cleanup.error.autorun"], itemName, mechanism, ex.Message);
        }
    }
}
