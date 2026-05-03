using Botkiller.App.Helpers;
using Botkiller.App.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading;
using System.Threading.Tasks;

namespace Botkiller.App.Services
{
    public sealed class RootkitScanner
    {
        private readonly DriverInspector driverInspector;
        private readonly WmiHelper wmiHelper;
        private readonly RegistryHelper registryHelper;
        private readonly TaskSchedulerHelper taskSchedulerHelper;
        private readonly EventLogHelper eventLogHelper;

        public RootkitScanner(DriverInspector driverInspector, WmiHelper wmiHelper, RegistryHelper registryHelper, TaskSchedulerHelper taskSchedulerHelper, EventLogHelper eventLogHelper)
        {
            this.driverInspector = driverInspector;
            this.wmiHelper = wmiHelper;
            this.registryHelper = registryHelper;
            this.taskSchedulerHelper = taskSchedulerHelper;
            this.eventLogHelper = eventLogHelper;
        }

        public Task<IList<RootkitFinding>> ScanAsync(IEnumerable<string> selectedChecks, CancellationToken cancellationToken, IProgress<ScanProgressInfo> progress)
        {
            return Task.Run(() => ScanInternal(new HashSet<string>(selectedChecks ?? new string[0], StringComparer.OrdinalIgnoreCase), cancellationToken, progress), cancellationToken);
        }

        private IList<RootkitFinding> ScanInternal(ISet<string> selectedChecks, CancellationToken cancellationToken, IProgress<ScanProgressInfo> progress)
        {
            var findings = new List<RootkitFinding>();
            var stages = 5;
            var stage = 0;

            if (selectedChecks.Contains("drivers") || selectedChecks.Contains("signatures") || selectedChecks.Contains("peHeaders") || selectedChecks.Contains("minifilters") || selectedChecks.Contains("correlation"))
            {
                progress?.Report(new ScanProgressInfo { Stage = "Rootkit", Message = "Analysiere Treiberinventar", Percent = (int)(++stage * 100.0 / stages) });
                ScanDrivers(findings, cancellationToken);
            }

            if (selectedChecks.Contains("bootIndicators"))
            {
                progress?.Report(new ScanProgressInfo { Stage = "Rootkit", Message = "Prüfe Boot- und Code-Integrity-Indikatoren", Percent = (int)(++stage * 100.0 / stages) });
                ScanBootIndicators(findings, cancellationToken);
            }

            if (selectedChecks.Contains("eventLogs"))
            {
                progress?.Report(new ScanProgressInfo { Stage = "Rootkit", Message = "Lese relevante Event Logs", Percent = (int)(++stage * 100.0 / stages) });
                ScanEventLogs(findings, cancellationToken);
            }

            if (selectedChecks.Contains("wmiConsistency"))
            {
                progress?.Report(new ScanProgressInfo { Stage = "Rootkit", Message = "Prüfe WMI-Konsistenz", Percent = (int)(++stage * 100.0 / stages) });
                ScanWmiConsistency(findings, cancellationToken);
            }

            if (selectedChecks.Contains("correlation"))
            {
                progress?.Report(new ScanProgressInfo { Stage = "Rootkit", Message = "Prüfe Aufgabenkonsistenz", Percent = (int)(++stage * 100.0 / stages) });
                ScanTaskConsistency(findings, cancellationToken);
            }

            return findings.OrderByDescending(item => item.RiskScore).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private void ScanDrivers(ICollection<RootkitFinding> findings, CancellationToken cancellationToken)
        {
            foreach (var driver in driverInspector.EnumerateDrivers())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!driver.FileExists)
                {
                    findings.Add(CreateFinding("Treiberdatei fehlt", driver.DisplayName ?? driver.ServiceName, driver.ResolvedFilePath, driver.RegistryImagePath, driver.ServiceName, 85, "Treiberdienst verweist auf fehlende Datei.", driver.ResolvedFilePath));
                }

                if (driver.SignatureStatus == SignatureState.Unsigned.ToString() || driver.SignatureStatus == SignatureState.Invalid.ToString() || driver.SignatureStatus == SignatureState.HeuristicTestSigned.ToString())
                {
                    findings.Add(CreateFinding("Treiber-Signatur", driver.DisplayName ?? driver.ServiceName, driver.ResolvedFilePath, driver.SignatureStatus, driver.ServiceName, 75, "Treiber ist nicht vertrauenswürdig signiert oder test-signiert.", driver.ResolvedFilePath));
                }

                if (!string.IsNullOrWhiteSpace(driver.ResolvedFilePath) && !driver.ResolvedFilePath.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\drivers"), StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add(CreateFinding("Ungewöhnlicher Treiberpfad", driver.DisplayName ?? driver.ServiceName, driver.ResolvedFilePath, driver.RegistryImagePath, driver.ServiceName, 60, "Treiber liegt außerhalb typischer Systempfade.", driver.ResolvedFilePath));
                }

                if (!string.IsNullOrWhiteSpace(driver.LoadedModulePath) && !string.IsNullOrWhiteSpace(driver.ResolvedFilePath) && !string.Equals(PathHelper.SafeGetFileName(driver.LoadedModulePath), PathHelper.SafeGetFileName(driver.ResolvedFilePath), StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add(CreateFinding("Pfad-Korrelation", driver.DisplayName ?? driver.ServiceName, driver.LoadedModulePath, driver.ResolvedFilePath, driver.ServiceName, 70, "Geladener Modulpfad und Registrypfad weichen ab.", driver.ResolvedFilePath));
                }

                if (!string.IsNullOrWhiteSpace(driver.WmiImagePath) && !string.IsNullOrWhiteSpace(driver.RegistryImagePath))
                {
                    var normalizedWmi = NormalizeDriverPath(driver.WmiImagePath);
                    var normalizedRegistry = NormalizeDriverPath(driver.RegistryImagePath);
                    if (!string.IsNullOrWhiteSpace(normalizedWmi) && !string.IsNullOrWhiteSpace(normalizedRegistry) && !string.Equals(PathHelper.SafeGetFileName(normalizedWmi), PathHelper.SafeGetFileName(normalizedRegistry), StringComparison.OrdinalIgnoreCase))
                    {
                        findings.Add(CreateFinding("SCM/WMI-Pfadabweichung", driver.DisplayName ?? driver.ServiceName, normalizedRegistry, normalizedWmi, driver.ServiceName, 68, "WMI- und Dienstkonfiguration verweisen auf unterschiedliche Treiberdateien.", normalizedRegistry));
                    }
                }

                if (driver.PeInspection != null && (driver.PeInspection.HasExecutableWritableSection || driver.PeInspection.HasHeaderAnomaly || driver.PeInspection.HasSizeAnomaly))
                {
                    findings.Add(CreateFinding("PE-Anomalie", driver.DisplayName ?? driver.ServiceName, driver.ResolvedFilePath, string.Join("; ", driver.PeInspection.Anomalies), driver.ServiceName, 65, "PE-Header oder Abschnittsmerkmale wirken auffällig.", driver.ResolvedFilePath));
                }

                if (driver.IsBootStart)
                {
                    findings.Add(CreateFinding("Boot-Start-Treiber", driver.DisplayName ?? driver.ServiceName, driver.ResolvedFilePath, driver.StartMode, driver.ServiceName, 35, "Boot- oder System-Start-Treiber besonders hervorheben.", driver.ResolvedFilePath));
                }

                if (driver.IsMinifilter && string.IsNullOrWhiteSpace(driver.MinifilterAltitude))
                {
                    findings.Add(CreateFinding("Minifilter-Konfiguration", driver.DisplayName ?? driver.ServiceName, driver.ResolvedFilePath, "Altitude fehlt", driver.ServiceName, 55, "Minifilter ohne Altitude ist unplausibel.", driver.ResolvedFilePath));
                }

                if (driver.IsLoaded && string.IsNullOrWhiteSpace(driver.RegistryImagePath))
                {
                    findings.Add(CreateFinding("Geladener Treiber ohne Dienstbezug", driver.DisplayName ?? driver.ServiceName, driver.LoadedModulePath, string.Empty, driver.ServiceName, 80, "Geladener Treiber konnte keinem registrierten Dienst zugeordnet werden.", driver.LoadedModulePath));
                }

                if (driver.IsLoaded && string.Equals(driver.StartMode, "Disabled", StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add(CreateFinding("Geladener deaktivierter Treiber", driver.DisplayName ?? driver.ServiceName, driver.ResolvedFilePath, driver.StartMode, driver.ServiceName, 72, "Treiber ist geladen, obwohl der Startmodus auf Disabled steht.", driver.ResolvedFilePath));
                }

                if (driver.IsLoaded && string.Equals(driver.StartMode, "Manual", StringComparison.OrdinalIgnoreCase) && !driver.IsBootStart)
                {
                    findings.Add(CreateFinding("Geladener Manual-Treiber", driver.DisplayName ?? driver.ServiceName, driver.ResolvedFilePath, driver.StartMode, driver.ServiceName, 42, "Treiber ist geladen, obwohl der Startmodus nur Manual angibt; Kontext prüfen.", driver.ResolvedFilePath));
                }
            }
        }

        private void ScanBootIndicators(ICollection<RootkitFinding> findings, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var controlLocation = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Control" };
            var systemStartOptions = Convert.ToString(registryHelper.GetValue(controlLocation, "SystemStartOptions", string.Empty), CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(systemStartOptions) && (systemStartOptions.IndexOf("TESTSIGNING", StringComparison.OrdinalIgnoreCase) >= 0 || systemStartOptions.IndexOf("NOINTEGRITYCHECKS", StringComparison.OrdinalIgnoreCase) >= 0 || systemStartOptions.IndexOf("DEBUG", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                findings.Add(CreateFinding("Boot-Konfiguration", "SystemStartOptions", controlLocation.ToString(), systemStartOptions, string.Empty, 70, "Boot-Optionen deuten auf gelockerte Integritäts- oder Debug-Einstellungen hin.", string.Empty));
            }

            var ciLocation = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Control\CI\Config" };
            foreach (var value in registryHelper.EnumerateValues(ciLocation))
            {
                cancellationToken.ThrowIfCancellationRequested();
                findings.Add(CreateFinding("Code Integrity Konfiguration", value.ValueName, ciLocation.ToString(), RegistryHelper.FormatValueData(value.ValueData), string.Empty, 40, "Code-Integrity-Einstellungen werden nur lesend berichtet.", string.Empty));
            }
        }

        private void ScanEventLogs(ICollection<RootkitFinding> findings, CancellationToken cancellationToken)
        {
            foreach (var logName in new[] { "Microsoft-Windows-CodeIntegrity/Operational", "System", "Microsoft-Windows-Windows Defender/Operational" })
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var entry in eventLogHelper.ReadRecentEntries(logName, 6))
                {
                    findings.Add(CreateFinding("Event Log Hinweis", logName, logName, entry, string.Empty, 30, "Relevanter Event-Log-Eintrag; heuristisch zu prüfen.", string.Empty));
                }
            }
        }

        private void ScanWmiConsistency(ICollection<RootkitFinding> findings, CancellationToken cancellationToken)
        {
            var filters = new HashSet<string>(wmiHelper.ExecuteQuery(@"\\.\root\subscription", "SELECT * FROM __EventFilter").Select(item => Convert.ToString(item.Path.RelativePath, CultureInfo.InvariantCulture)), StringComparer.OrdinalIgnoreCase);
            var consumers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var type in new[] { "CommandLineEventConsumer", "ActiveScriptEventConsumer" })
            {
                foreach (var consumer in wmiHelper.ExecuteQuery(@"\\.\root\subscription", "SELECT * FROM " + type))
                {
                    consumers.Add(Convert.ToString(consumer.Path.RelativePath, CultureInfo.InvariantCulture));
                }
            }

            foreach (var binding in wmiHelper.ExecuteQuery(@"\\.\root\subscription", "SELECT * FROM __FilterToConsumerBinding"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var consumer = Convert.ToString(binding["Consumer"], CultureInfo.InvariantCulture);
                var filter = Convert.ToString(binding["Filter"], CultureInfo.InvariantCulture);
                if (!filters.Contains(filter) || !consumers.Contains(consumer))
                {
                    findings.Add(CreateFinding("WMI-Orphan-Binding", consumer, Convert.ToString(binding.Path, CultureInfo.InvariantCulture), filter, string.Empty, 65, "WMI-Binding verweist auf fehlenden Filter oder Consumer.", string.Empty));
                }
            }
        }

        private void ScanTaskConsistency(ICollection<RootkitFinding> findings, CancellationToken cancellationToken)
        {
            var tasks = new HashSet<string>(taskSchedulerHelper.EnumerateTasks(true).Select(task => task.Path.TrimStart('\\')), StringComparer.OrdinalIgnoreCase);
            var tasksRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "Tasks");
            if (!PathHelper.SafeDirectoryExists(tasksRoot))
            {
                return;
            }

            foreach (var file in PathHelper.SafeEnumerateFiles(tasksRoot, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = file.Substring(tasksRoot.Length).TrimStart('\\');
                if (!tasks.Contains(relative))
                {
                    findings.Add(CreateFinding("Verwaiste Aufgaben-Datei", relative, file, "Nicht über COM enumerierbar", string.Empty, 60, "Task-Datei existiert im Dateisystem, aber nicht in der COM-Enumeration.", file));
                }
            }
        }

        private static RootkitFinding CreateFinding(string findingType, string name, string sourcePath, string evidence, string serviceName, int riskScore, string rationale, string filePath)
        {
            return new RootkitFinding
            {
                Category = ScanCategory.Rootkit,
                Mechanism = "Treiber-/Integritätsprüfung",
                Name = name,
                SourcePath = sourcePath,
                TargetCommand = evidence,
                UserContext = "System",
                StartType = string.Empty,
                SignatureStatus = "Heuristik",
                Publisher = string.Empty,
                Sha256 = string.Empty,
                Status = "Hinweis",
                RiskScore = riskScore,
                SuggestedAction = "ReviewManually",
                ChangeCapability = ChangeCapability.ScanOnly,
                Details = evidence,
                Rationale = rationale,
                FindingType = findingType,
                Evidence = evidence,
                CorrelatedServiceName = serviceName,
                HeuristicOnly = true,
                FilePath = filePath
            };
        }

        private static string NormalizeDriverPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            var normalized = PathHelper.NormalizeExecutablePath(rawPath.Replace("\\SystemRoot\\", Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\").Replace(@"\SystemRoot\", Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\"));
            return normalized.StartsWith("\\??\\", StringComparison.OrdinalIgnoreCase) ? normalized.Substring(4) : normalized;
        }
    }
}
