using Botkiller.App.Helpers;
using Botkiller.App.Models;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Botkiller.App.Services
{
    public sealed class AutorunScanner
    {
        private static readonly HashSet<string> ExplorerComMechanismKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "previewHandlers",
            "namespaceExtensions",
            "explorerVerbHandlers",
            "browserHelperObjects",
            "shellExtensionsApproved",
            "explorerBars",
            "contextMenuHandlers",
            "iconOverlayHandlers",
            "copyHookHandlers",
            "propertySheetHandlers",
            "dragDropHandlers",
            "columnHandlers",
            "shellExecuteHooks",
            "sharedTaskScheduler",
            "ssodl"
        };

        private static readonly HashSet<string> SystemLikeBinaryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "svchost.exe",
            "lsass.exe",
            "explorer.exe",
            "winlogon.exe",
            "services.exe",
            "taskhostw.exe",
            "csrss.exe",
            "smss.exe"
        };

        private readonly RegistryHelper registryHelper;
        private readonly TaskSchedulerHelper taskSchedulerHelper;
        private readonly WmiHelper wmiHelper;
        private readonly SignatureVerifier signatureVerifier;
        private readonly LogService logService;

        public AutorunScanner(RegistryHelper registryHelper, TaskSchedulerHelper taskSchedulerHelper, WmiHelper wmiHelper, SignatureVerifier signatureVerifier, LogService logService)
        {
            this.registryHelper = registryHelper;
            this.taskSchedulerHelper = taskSchedulerHelper;
            this.wmiHelper = wmiHelper;
            this.signatureVerifier = signatureVerifier;
            this.logService = logService;
        }

        public Task<IList<AutorunItem>> ScanAsync(IEnumerable<string> selectedMechanismKeys, CancellationToken cancellationToken, IProgress<ScanProgressInfo> progress)
        {
            return Task.Run(() => ScanInternal(selectedMechanismKeys ?? new string[0], cancellationToken, progress), cancellationToken);
        }

        private IList<AutorunItem> ScanInternal(IEnumerable<string> selectedMechanismKeys, CancellationToken cancellationToken, IProgress<ScanProgressInfo> progress)
        {
            var selected = new HashSet<string>(selectedMechanismKeys, StringComparer.OrdinalIgnoreCase);
            var results = new List<AutorunItem>();
            var stages = 14;
            var stage = 0;

            if (selected.Contains("startupFolderCurrentUser") || selected.Contains("startupFolderAllUsers"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne Startup-Ordner"));
                ScanStartupFolders(results, selected, cancellationToken);
            }

            if (selected.Contains("registryRun") || selected.Contains("registryRunOnce") || selected.Contains("wow6432Run") || selected.Contains("wow6432RunOnce") || selected.Contains("policiesExplorerRun") || selected.Contains("legacyRunServices") || selected.Contains("legacyRunServicesOnce") || selected.Contains("legacyWindowsLoadKeys") || selected.Contains("commandProcessorAutoRun") || selected.Contains("runOnceEx") || selected.Contains("terminalServerInstallRun") || selected.Contains("terminalServerInstallRunOnce"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne Registry-Run-Mechanismen"));
                ScanRunLikeKeys(results, selected, cancellationToken);
            }

            if (selected.Contains("startupApproved") || selected.Contains("appxStartupTasks"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne StartupApproved"));
                ScanStartupApproved(results, selected, cancellationToken);
            }

            if (selected.Contains("scheduledTasks") || selected.Contains("scheduledTasksLogon") || selected.Contains("scheduledTasksBoot"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne geplante Aufgaben"));
                ScanScheduledTasks(results, selected, cancellationToken);
            }

            if (selected.Contains("winlogonShell") || selected.Contains("winlogonUserinit") || selected.Contains("winlogonNotify"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne Winlogon"));
                ScanWinlogon(results, selected, cancellationToken);
            }

            if (selected.Contains("appInitDlls") || selected.Contains("ifeoDebugger") || selected.Contains("silentProcessExit") || selected.Contains("appCertDlls"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne Prozess-Hijack-Persistenz"));
                ScanImageHijacks(results, selected, cancellationToken);
            }

            if (selected.Contains("wmiPermanentEvents"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne WMI-Subscriptions"));
                ScanWmiPermanentEvents(results, cancellationToken);
            }

            if (selected.Contains("activeSetup") || selected.Contains("bootExecute"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne Active Setup und BootExecute"));
                ScanActiveSetupAndBootExecute(results, selected, cancellationToken);
            }

            if (selected.Contains("shellExecuteHooks") || selected.Contains("sharedTaskScheduler") || selected.Contains("ssodl") || selected.Contains("previewHandlers") || selected.Contains("namespaceExtensions") || selected.Contains("explorerVerbHandlers") || selected.Contains("browserHelperObjects") || selected.Contains("shellExtensionsApproved") || selected.Contains("explorerBars") || selected.Contains("contextMenuHandlers") || selected.Contains("iconOverlayHandlers") || selected.Contains("copyHookHandlers") || selected.Contains("propertySheetHandlers") || selected.Contains("dragDropHandlers") || selected.Contains("columnHandlers"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne Shell-COM-Hooks"));
                ScanShellHooks(results, selected, cancellationToken);
            }

            if (selected.Contains("logonScripts") || selected.Contains("gpScripts") || selected.Contains("userinitMprLogonScript"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne Skript-Persistenz"));
                ScanScripts(results, selected, cancellationToken);
            }

            if (selected.Contains("lsaAuthenticationPackages") || selected.Contains("lsaSecuritySupportProviders") || selected.Contains("lsaNotificationPackages"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne LSA-Pakete"));
                ScanLsa(results, selected, cancellationToken);
            }

            if (selected.Contains("printMonitors") || selected.Contains("portMonitors") || selected.Contains("networkProviders") || selected.Contains("winsockProviders"))
            {
                progress?.Report(Stage(++stage, stages, "Scanne Systemprovider"));
                ScanProviders(results, selected, cancellationToken);
            }

            return results.OrderByDescending(item => item.RiskScore).ThenBy(item => item.Mechanism).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private void ScanStartupFolders(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            if (selected.Contains("startupFolderCurrentUser"))
            {
                ScanStartupFolder(results, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Startup-Ordner (aktueller Benutzer)", "startupFolderCurrentUser", "Aktueller Benutzer", cancellationToken);
            }

            if (selected.Contains("startupFolderAllUsers"))
            {
                ScanStartupFolder(results, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Startup-Ordner (alle Benutzer)", "startupFolderAllUsers", "Alle Benutzer", cancellationToken);
            }
        }

        private void ScanStartupFolder(ICollection<AutorunItem> results, string folderPath, string mechanismName, string mechanismKey, string userContext, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !PathHelper.SafeDirectoryExists(folderPath))
            {
                return;
            }

            foreach (var file in PathHelper.SafeEnumerateFiles(folderPath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var target = file;
                var command = file;

                if (string.Equals(PathHelper.SafeGetExtension(file), ".lnk", StringComparison.OrdinalIgnoreCase) && TryResolveShortcut(file, out var shortcutTarget, out var arguments))
                {
                    target = shortcutTarget;
                    command = string.IsNullOrWhiteSpace(arguments) ? shortcutTarget : shortcutTarget + " " + arguments;
                }

                var item = CreateBaseItem(mechanismKey, mechanismName, PathHelper.SafeGetFileName(file), file, command, userContext, ChangeCapability.SafeApply, SuggestedActionKind.Quarantine, AutorunItemType.StartupFolderFile, false);
                item.OriginalFilePath = file;
                item.StartType = "Folder";
                EnrichItem(item, target, true);
                results.Add(item);
            }
        }

        private void ScanRunLikeKeys(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            if (selected.Contains("registryRun"))
            {
                ScanValueLocations(results, "registryRun", "Registry Run", new[]
                {
                    new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\Run" },
                    new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\Run" }
                }, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
                ScanLoadedUserValueLocations(results, "registryRun", "Registry Run", @"Software\Microsoft\Windows\CurrentVersion\Run", RegistryViewKind.Default, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
            }

            if (selected.Contains("registryRunOnce"))
            {
                ScanValueLocations(results, "registryRunOnce", "Registry RunOnce", new[]
                {
                    new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\RunOnce" },
                    new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\RunOnce" }
                }, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
                ScanLoadedUserValueLocations(results, "registryRunOnce", "Registry RunOnce", @"Software\Microsoft\Windows\CurrentVersion\RunOnce", RegistryViewKind.Default, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
            }

            if (selected.Contains("wow6432Run"))
            {
                ScanValueLocations(results, "wow6432Run", "WOW6432 Run", new[]
                {
                    new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Registry32, Path = @"Software\Microsoft\Windows\CurrentVersion\Run" },
                    new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Registry32, Path = @"Software\Microsoft\Windows\CurrentVersion\Run" }
                }, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
                ScanLoadedUserValueLocations(results, "wow6432Run", "WOW6432 Run", @"Software\Microsoft\Windows\CurrentVersion\Run", RegistryViewKind.Registry32, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
            }

            if (selected.Contains("wow6432RunOnce"))
            {
                ScanValueLocations(results, "wow6432RunOnce", "WOW6432 RunOnce", new[]
                {
                    new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Registry32, Path = @"Software\Microsoft\Windows\CurrentVersion\RunOnce" },
                    new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Registry32, Path = @"Software\Microsoft\Windows\CurrentVersion\RunOnce" }
                }, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
                ScanLoadedUserValueLocations(results, "wow6432RunOnce", "WOW6432 RunOnce", @"Software\Microsoft\Windows\CurrentVersion\RunOnce", RegistryViewKind.Registry32, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
            }

            if (selected.Contains("policiesExplorerRun"))
            {
                ScanValueLocations(results, "policiesExplorerRun", "Policies Explorer Run", new[]
                {
                    new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run" },
                    new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run" }
                }, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
                ScanLoadedUserValueLocations(results, "policiesExplorerRun", "Policies Explorer Run", @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run", RegistryViewKind.Default, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
            }

            if (selected.Contains("legacyRunServices"))
            {
                ScanValueLocations(results, "legacyRunServices", "Legacy RunServices", new[]
                {
                    new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\RunServices" },
                    new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\RunServices" }
                }, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
                ScanLoadedUserValueLocations(results, "legacyRunServices", "Legacy RunServices", @"Software\Microsoft\Windows\CurrentVersion\RunServices", RegistryViewKind.Default, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
            }

            if (selected.Contains("legacyRunServicesOnce"))
            {
                ScanValueLocations(results, "legacyRunServicesOnce", "Legacy RunServicesOnce", new[]
                {
                    new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\RunServicesOnce" },
                    new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\RunServicesOnce" }
                }, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
                ScanLoadedUserValueLocations(results, "legacyRunServicesOnce", "Legacy RunServicesOnce", @"Software\Microsoft\Windows\CurrentVersion\RunServicesOnce", RegistryViewKind.Default, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
            }

            if (selected.Contains("legacyWindowsLoadKeys"))
            {
                ScanSpecificValue(results, "legacyWindowsLoadKeys", "Legacy Windows Load", new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows NT\CurrentVersion\Windows" }, "load", ChangeCapability.SafeApply, cancellationToken);
                ScanSpecificValue(results, "legacyWindowsLoadKeys", "Legacy Windows Run", new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows NT\CurrentVersion\Windows" }, "run", ChangeCapability.SafeApply, cancellationToken);
                ScanSpecificValue(results, "legacyWindowsLoadKeys", "Legacy Windows Load", new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows NT\CurrentVersion\Windows" }, "load", ChangeCapability.SafeApply, cancellationToken);
                ScanLoadedUserSpecificValue(results, "legacyWindowsLoadKeys", "Legacy Windows Load", @"Software\Microsoft\Windows NT\CurrentVersion\Windows", "load", RegistryViewKind.Default, ChangeCapability.SafeApply, cancellationToken);
                ScanLoadedUserSpecificValue(results, "legacyWindowsLoadKeys", "Legacy Windows Run", @"Software\Microsoft\Windows NT\CurrentVersion\Windows", "run", RegistryViewKind.Default, ChangeCapability.SafeApply, cancellationToken);
            }

            if (selected.Contains("commandProcessorAutoRun"))
            {
                ScanCommandProcessorAutoRun(results, cancellationToken);
            }

            if (selected.Contains("runOnceEx"))
            {
                ScanRunOnceEx(results, cancellationToken);
            }

            if (selected.Contains("terminalServerInstallRun"))
            {
                ScanTerminalServerInstallRunValues(results, "terminalServerInstallRun", "Terminal Server Install Run", "Run", cancellationToken);
            }

            if (selected.Contains("terminalServerInstallRunOnce"))
            {
                ScanTerminalServerInstallRunValues(results, "terminalServerInstallRunOnce", "Terminal Server Install RunOnce", "RunOnce", cancellationToken);
            }
        }

        private void ScanStartupApproved(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            var baseLocations = new List<Tuple<string, string>>();
            if (selected.Contains("startupApproved"))
            {
                baseLocations.Add(Tuple.Create("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run", "StartupApproved Run"));
                baseLocations.Add(Tuple.Create("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run32", "StartupApproved Run32"));
                baseLocations.Add(Tuple.Create("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder", "StartupApproved StartupFolder"));
            }

            if (selected.Contains("appxStartupTasks"))
            {
                baseLocations.Add(Tuple.Create("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupTask", "AppX Startup Tasks"));
            }

            foreach (var pair in baseLocations)
            {
                var mechanismKey = pair.Item1.IndexOf("StartupTask", StringComparison.OrdinalIgnoreCase) >= 0 ? "appxStartupTasks" : "startupApproved";
                var itemType = pair.Item1.IndexOf("StartupTask", StringComparison.OrdinalIgnoreCase) >= 0 ? AutorunItemType.AppxStartupTask : AutorunItemType.StartupApprovedState;
                foreach (var hive in new[] { RegistryHiveName.CurrentUser, RegistryHiveName.LocalMachine })
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var location = new RegistryLocation { Hive = hive, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = pair.Item1 };
                    ScanStartupApprovedLocation(results, mechanismKey, pair.Item2, location, GetUserContext(hive), itemType);
                }

                foreach (var userLocation in EnumerateAdditionalUserLocations(pair.Item1, RegistryViewKind.Default))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ScanStartupApprovedLocation(results, mechanismKey, pair.Item2, userLocation.Item1, userLocation.Item2, itemType);
                }
            }
        }

        private void ScanScheduledTasks(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            var tasks = taskSchedulerHelper.EnumerateTasks(true);

            foreach (var task in tasks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var hasLogon = task.TriggerKinds.Any(kind => string.Equals(kind, "Logon", StringComparison.OrdinalIgnoreCase));
                var hasBoot = task.TriggerKinds.Any(kind => string.Equals(kind, "Boot", StringComparison.OrdinalIgnoreCase));
                var include = selected.Contains("scheduledTasks") || (selected.Contains("scheduledTasksLogon") && hasLogon) || (selected.Contains("scheduledTasksBoot") && hasBoot);
                if (!include)
                {
                    continue;
                }

                var mechanism = hasBoot ? "Geplante Aufgabe (Boot/Startup)" : hasLogon ? "Geplante Aufgabe (Logon)" : "Geplante Aufgabe";
                var item = CreateBaseItem(hasBoot ? "scheduledTasksBoot" : hasLogon ? "scheduledTasksLogon" : "scheduledTasks", mechanism, task.Name, task.Path, task.ActionSummary, string.IsNullOrWhiteSpace(task.UserContext) ? "Task Scheduler" : task.UserContext, ChangeCapability.SafeApply, SuggestedActionKind.Disable, AutorunItemType.ScheduledTask, task.Hidden);
                item.ScheduledTaskPath = task.Path;
                item.ScheduledTaskWasEnabled = task.Enabled;
                item.StartType = task.Enabled ? "Enabled" : "Disabled";
                EnrichItem(item, PathHelper.NormalizeExecutablePath(task.ActionSummary), true);
                if (!task.Path.StartsWith("\\Microsoft\\Windows\\", StringComparison.OrdinalIgnoreCase))
                {
                    BumpRiskAndRationale(item, 10, "Task liegt außerhalb des Microsoft-Windows-Namespace.");
                }
                if (string.IsNullOrWhiteSpace(task.Author))
                {
                    BumpRiskAndRationale(item, 5, "Task enthält keinen Author-Eintrag.");
                }
                if (task.Hidden)
                {
                    BumpRiskAndRationale(item, 15, "Aufgabe ist versteckt.");
                }
                if (task.Hidden && (hasLogon || hasBoot))
                {
                    BumpRiskAndRationale(item, 10, "Versteckter Task mit Logon- oder Boot-Trigger.");
                }
                results.Add(item);
            }
        }

        private void ScanWinlogon(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            var location = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon" };
            if (selected.Contains("winlogonShell"))
            {
                ScanSpecificValue(results, "winlogonShell", "Winlogon Shell", location, "Shell", ChangeCapability.ScanOnly, cancellationToken, value => !string.Equals(Convert.ToString(value, CultureInfo.InvariantCulture), "explorer.exe", StringComparison.OrdinalIgnoreCase));
            }

            if (selected.Contains("winlogonUserinit"))
            {
                ScanSpecificValue(results, "winlogonUserinit", "Winlogon Userinit", location, "Userinit", ChangeCapability.ScanOnly, cancellationToken, value => !Convert.ToString(value, CultureInfo.InvariantCulture).StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.System).TrimEnd('\\') + "\\userinit.exe", StringComparison.OrdinalIgnoreCase));
            }

            if (selected.Contains("winlogonNotify"))
            {
                var notifyLocation = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon\Notify" };
                foreach (var subKey in registryHelper.GetSubKeyNames(notifyLocation))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var subLocation = new RegistryLocation { Hive = notifyLocation.Hive, View = notifyLocation.View, Path = notifyLocation.Path + "\\" + subKey };
                    var dllName = Convert.ToString(registryHelper.GetValue(subLocation, "DLLName", string.Empty), CultureInfo.InvariantCulture);
                    var item = CreateBaseItem("winlogonNotify", "Winlogon Notify", subKey, subLocation.ToString(), dllName, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                    EnrichItem(item, dllName, true);
                    results.Add(item);
                }
            }
        }

        private void ScanImageHijacks(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            if (selected.Contains("appInitDlls"))
            {
                var location = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = @"Software\Microsoft\Windows NT\CurrentVersion\Windows" };
                var appInit = Convert.ToString(registryHelper.GetValue(location, "AppInit_DLLs", string.Empty), CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(appInit))
                {
                    foreach (var dll in appInit.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var item = CreateBaseItem("appInitDlls", "AppInit DLLs", PathHelper.SafeGetFileName(dll), location.ToString(), dll, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistryValue, false);
                        item.RegistryLocation = location;
                        item.RegistryValueName = "AppInit_DLLs";
                        item.RegistryValueKind = RegistryValueKind.String.ToString();
                        item.SerializedValueData = appInit;
                        EnrichItem(item, dll, true);
                        results.Add(item);
                    }
                }
            }

            if (selected.Contains("ifeoDebugger"))
            {
                ScanRegistrySubKeyValuePairs(results, @"Software\Microsoft\Windows NT\CurrentVersion\Image File Execution Options", "ifeoDebugger", "IFEO Debugger", "Debugger", ChangeCapability.SafeApply, cancellationToken);
            }

            if (selected.Contains("silentProcessExit"))
            {
                ScanRegistrySubKeyValuePairs(results, @"Software\Microsoft\Windows NT\CurrentVersion\SilentProcessExit", "silentProcessExit", "SilentProcessExit MonitorProcess", "MonitorProcess", ChangeCapability.SafeApply, cancellationToken);
            }

            if (selected.Contains("appCertDlls"))
            {
                ScanAppCertDlls(results, cancellationToken);
            }
        }

        private void ScanWmiPermanentEvents(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var consumers = wmiHelper.ExecuteQuery(@"\\.\root\subscription", "SELECT * FROM CommandLineEventConsumer");
            foreach (var consumer in consumers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var command = Convert.ToString(consumer["CommandLineTemplate"], CultureInfo.InvariantCulture);
                var item = CreateBaseItem("wmiPermanentEvents", "WMI CommandLine Consumer", Convert.ToString(consumer["Name"], CultureInfo.InvariantCulture), Convert.ToString(consumer.Path, CultureInfo.InvariantCulture), command, "WMI", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.WmiSubscription, false);
                EnrichItem(item, command, true);
                results.Add(item);
            }

            var scripts = wmiHelper.ExecuteQuery(@"\\.\root\subscription", "SELECT * FROM ActiveScriptEventConsumer");
            foreach (var script in scripts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var target = Convert.ToString(script["ScriptingEngine"], CultureInfo.InvariantCulture);
                var item = CreateBaseItem("wmiPermanentEvents", "WMI ActiveScript Consumer", Convert.ToString(script["Name"], CultureInfo.InvariantCulture), Convert.ToString(script.Path, CultureInfo.InvariantCulture), target, "WMI", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.WmiSubscription, false);
                item.SignatureStatus = "Nicht anwendbar";
                item.RiskScore = 70;
                item.Rationale = "Permanente WMI-Skript-Subscription ist ein häufiger Persistenzmechanismus.";
                results.Add(item);
            }

            var bindings = wmiHelper.ExecuteQuery(@"\\.\root\subscription", "SELECT * FROM __FilterToConsumerBinding");
            foreach (var binding in bindings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = CreateBaseItem("wmiPermanentEvents", "WMI FilterToConsumerBinding", Convert.ToString(binding["Consumer"], CultureInfo.InvariantCulture), Convert.ToString(binding.Path, CultureInfo.InvariantCulture), Convert.ToString(binding["Filter"], CultureInfo.InvariantCulture), "WMI", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.WmiSubscription, false);
                item.SignatureStatus = "Nicht anwendbar";
                item.RiskScore = 60;
                item.Rationale = "WMI-Bindings werden nur berichtet; Änderungen erfolgen nicht automatisch.";
                results.Add(item);
            }
        }

        private void ScanActiveSetupAndBootExecute(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            if (selected.Contains("activeSetup"))
            {
                foreach (var view in RegistryHelper.GetViewsToScan())
                {
                    var baseLocation = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = view, Path = @"Software\Microsoft\Active Setup\Installed Components" };
                    foreach (var subKey in registryHelper.GetSubKeyNames(baseLocation))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var location = new RegistryLocation { Hive = baseLocation.Hive, View = baseLocation.View, Path = baseLocation.Path + "\\" + subKey };
                        var stubPath = Convert.ToString(registryHelper.GetValue(location, "StubPath", string.Empty), CultureInfo.InvariantCulture);
                        if (string.IsNullOrWhiteSpace(stubPath))
                        {
                            continue;
                        }

                        var item = CreateBaseItem("activeSetup", "Active Setup", subKey, location.ToString(), stubPath, "All Users", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                        EnrichItem(item, stubPath, true);
                        results.Add(item);
                    }
                }
            }

            if (selected.Contains("bootExecute"))
            {
                var location = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Control\Session Manager" };
                var bootExecute = registryHelper.GetValue(location, "BootExecute", null);
                var entries = bootExecute as string[];
                if (entries != null)
                {
                    foreach (var entry in entries.Where(value => !string.Equals(value, "autocheck autochk *", StringComparison.OrdinalIgnoreCase)))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var item = CreateBaseItem("bootExecute", "BootExecute", "BootExecute", location.ToString(), entry, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistryMultiStringEntry, true);
                        item.RegistryLocation = location;
                        item.RegistryValueName = "BootExecute";
                        item.RegistryValueKind = RegistryValueKind.MultiString.ToString();
                        item.SerializedValueData = entry;
                        item.RiskScore = 80;
                        item.Rationale = "Abweichende BootExecute-Einträge werden nur berichtet, da Änderungen am Session Manager heikel sind.";
                        results.Add(item);
                    }
                }
            }
        }

        private void ScanShellHooks(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            if (selected.Contains("previewHandlers"))
            {
                ScanPreviewHandlers(results, cancellationToken);
            }

            if (selected.Contains("namespaceExtensions"))
            {
                ScanNamespaceExtensions(results, cancellationToken);
            }

            if (selected.Contains("explorerVerbHandlers"))
            {
                ScanExplorerVerbHandlers(results, cancellationToken);
            }

            if (selected.Contains("shellExecuteHooks"))
            {
                ScanClsidValueList(results, "shellExecuteHooks", "ShellExecuteHooks", @"Software\Microsoft\Windows\CurrentVersion\Explorer\ShellExecuteHooks", cancellationToken);
            }

            if (selected.Contains("sharedTaskScheduler"))
            {
                ScanClsidValueList(results, "sharedTaskScheduler", "SharedTaskScheduler", @"Software\Microsoft\Windows\CurrentVersion\Explorer\SharedTaskScheduler", cancellationToken);
            }

            if (selected.Contains("ssodl"))
            {
                ScanClsidValueList(results, "ssodl", "Shell Service Object Delay Load", @"Software\Microsoft\Windows\CurrentVersion\ShellServiceObjectDelayLoad", cancellationToken);
            }

            if (selected.Contains("browserHelperObjects"))
            {
                ScanBrowserHelperObjects(results, cancellationToken);
            }

            if (selected.Contains("shellExtensionsApproved"))
            {
                ScanShellExtensionsApproved(results, cancellationToken);
            }

            if (selected.Contains("explorerBars"))
            {
                ScanExplorerBars(results, cancellationToken);
            }

            if (selected.Contains("contextMenuHandlers"))
            {
                ScanContextMenuHandlers(results, cancellationToken);
            }

            if (selected.Contains("iconOverlayHandlers"))
            {
                ScanIconOverlayHandlers(results, cancellationToken);
            }

            if (selected.Contains("copyHookHandlers"))
            {
                ScanCopyHookHandlers(results, cancellationToken);
            }

            if (selected.Contains("propertySheetHandlers"))
            {
                ScanPropertySheetHandlers(results, cancellationToken);
            }

            if (selected.Contains("dragDropHandlers"))
            {
                ScanDragDropHandlers(results, cancellationToken);
            }

            if (selected.Contains("columnHandlers"))
            {
                ScanColumnHandlers(results, cancellationToken);
            }
        }

        private void ScanScripts(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            if (selected.Contains("logonScripts") || selected.Contains("gpScripts"))
            {
                var scriptBranches = new[]
                {
                    Tuple.Create("logonScripts", "Gruppenrichtlinie Logon Scripts", @"Software\Microsoft\Windows\CurrentVersion\Group Policy\Scripts\Logon"),
                    Tuple.Create("gpScripts", "Gruppenrichtlinie Startup Scripts", @"Software\Microsoft\Windows\CurrentVersion\Group Policy\Scripts\Startup")
                };

                foreach (var branch in scriptBranches)
                {
                    if (!selected.Contains(branch.Item1))
                    {
                        continue;
                    }

                    foreach (var hive in new[] { RegistryHiveName.CurrentUser, RegistryHiveName.LocalMachine })
                    {
                        var root = new RegistryLocation { Hive = hive, View = Environment.Is64BitOperatingSystem ? RegistryViewKind.Registry64 : RegistryViewKind.Default, Path = branch.Item3 };
                        foreach (var parent in registryHelper.GetSubKeyNames(root))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var firstLevel = new RegistryLocation { Hive = hive, View = root.View, Path = root.Path + "\\" + parent };
                            foreach (var child in registryHelper.GetSubKeyNames(firstLevel))
                            {
                                var location = new RegistryLocation { Hive = hive, View = root.View, Path = firstLevel.Path + "\\" + child };
                                var script = Convert.ToString(registryHelper.GetValue(location, "Script", string.Empty), CultureInfo.InvariantCulture);
                                var parameters = Convert.ToString(registryHelper.GetValue(location, "Parameters", string.Empty), CultureInfo.InvariantCulture);
                                if (string.IsNullOrWhiteSpace(script))
                                {
                                    continue;
                                }

                                var item = CreateBaseItem(branch.Item1, branch.Item2, PathHelper.SafeGetFileName(script), location.ToString(), (script + " " + parameters).Trim(), GetUserContext(hive), ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                                EnrichItem(item, script, true);
                                results.Add(item);
                            }
                        }
                    }
                }

                ScanGroupPolicyScriptFolders(results, selected, cancellationToken);
            }

            if (selected.Contains("userinitMprLogonScript"))
            {
                var location = new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Environment" };
                ScanSpecificValue(results, "userinitMprLogonScript", "UserInitMprLogonScript", location, "UserInitMprLogonScript", ChangeCapability.SafeApply, cancellationToken);
                ScanLoadedUserSpecificValue(results, "userinitMprLogonScript", "UserInitMprLogonScript", @"Environment", "UserInitMprLogonScript", RegistryViewKind.Default, ChangeCapability.SafeApply, cancellationToken);
            }
        }

        private void ScanLsa(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            var baseLocation = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Control\Lsa" };
            if (selected.Contains("lsaAuthenticationPackages"))
            {
                ScanMultiStringValue(results, "lsaAuthenticationPackages", "LSA Authentication Packages", baseLocation, "Authentication Packages", cancellationToken);
            }

            if (selected.Contains("lsaSecuritySupportProviders"))
            {
                ScanMultiStringValue(results, "lsaSecuritySupportProviders", "Security Support Providers", baseLocation, "Security Packages", cancellationToken);
                ScanMultiStringValue(results, "lsaSecuritySupportProviders", "Security Support Providers (OSConfig)", new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Control\Lsa\OSConfig" }, "Security Packages", cancellationToken);
            }

            if (selected.Contains("lsaNotificationPackages"))
            {
                ScanMultiStringValue(results, "lsaNotificationPackages", "LSA Notification Packages", baseLocation, "Notification Packages", cancellationToken);
            }
        }

        private void ScanProviders(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            var controlPath = @"SYSTEM\CurrentControlSet\Control\Print\Monitors";
            if (selected.Contains("printMonitors") || selected.Contains("portMonitors"))
            {
                var root = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = controlPath };
                foreach (var subKey in registryHelper.GetSubKeyNames(root))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var location = new RegistryLocation { Hive = root.Hive, View = root.View, Path = root.Path + "\\" + subKey };
                    var driver = Convert.ToString(registryHelper.GetValue(location, "Driver", string.Empty), CultureInfo.InvariantCulture);
                    if (selected.Contains("printMonitors"))
                    {
                        var item = CreateBaseItem("printMonitors", "Print Monitor", subKey, location.ToString(), driver, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                        EnrichItem(item, driver, true);
                        results.Add(item);
                    }

                    if (selected.Contains("portMonitors"))
                    {
                        var item = CreateBaseItem("portMonitors", "Port Monitor", subKey, location.ToString(), driver, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                        EnrichItem(item, driver, true);
                        results.Add(item);
                    }
                }
            }

            if (selected.Contains("networkProviders"))
            {
                var orderLocation = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Control\NetworkProvider\Order" };
                var providerOrder = Convert.ToString(registryHelper.GetValue(orderLocation, "ProviderOrder", string.Empty), CultureInfo.InvariantCulture);
                foreach (var provider in providerOrder.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var trimmed = provider.Trim();
                    var serviceLocation = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Services\" + trimmed + @"\NetworkProvider" };
                    var providerPath = Convert.ToString(registryHelper.GetValue(serviceLocation, "ProviderPath", string.Empty), CultureInfo.InvariantCulture);
                    var item = CreateBaseItem("networkProviders", "Network Provider", trimmed, serviceLocation.ToString(), providerPath, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                    EnrichItem(item, providerPath, false);
                    results.Add(item);
                }
            }

            if (selected.Contains("winsockProviders"))
            {
                ScanWinsockCatalog(results, @"SYSTEM\CurrentControlSet\Services\WinSock2\Parameters\Protocol_Catalog9\Catalog_Entries64", "winsockProviders", "Winsock Protocol Catalog", cancellationToken);
                ScanWinsockCatalog(results, @"SYSTEM\CurrentControlSet\Services\WinSock2\Parameters\NameSpace_Catalog5\Catalog_Entries64", "winsockProviders", "Winsock Namespace Catalog", cancellationToken);
            }
        }

        private void ScanWinsockCatalog(ICollection<AutorunItem> results, string path, string mechanismKey, string mechanismName, CancellationToken cancellationToken)
        {
            var root = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = path };
            foreach (var subKey in registryHelper.GetSubKeyNames(root))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var location = new RegistryLocation { Hive = root.Hive, View = root.View, Path = root.Path + "\\" + subKey };
                var packed = registryHelper.GetValue(location, "PackedCatalogItem", null) as byte[];
                var target = packed == null ? string.Empty : string.Format(CultureInfo.InvariantCulture, "PackedCatalogItem ({0} bytes)", packed.Length);
                var item = CreateBaseItem(mechanismKey, mechanismName, subKey, location.ToString(), target, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                item.SignatureStatus = "Nicht anwendbar";
                item.RiskScore = 40;
                item.Rationale = "Winsock-Katalogeinträge werden nur berichtend erfasst.";
                results.Add(item);
            }
        }

        private void ScanLoadedUserValueLocations(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, string relativePath, RegistryViewKind view, ChangeCapability capability, SuggestedActionKind action, CancellationToken cancellationToken)
        {
            foreach (var location in EnumerateAdditionalUserLocations(relativePath, view))
            {
                foreach (var value in registryHelper.EnumerateValues(location.Item1))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(value.ValueName))
                    {
                        continue;
                    }

                    var command = RegistryHelper.FormatValueData(value.ValueData);
                    var item = CreateBaseItem(mechanismKey, mechanismName, value.ValueName, location.Item1.ToString(), command, location.Item2, capability, action, AutorunItemType.RegistryValue, false);
                    item.RegistryLocation = location.Item1;
                    item.RegistryValueName = value.ValueName;
                    item.RegistryValueKind = value.ValueKind.ToString();
                    item.SerializedValueData = registryHelper.SerializeValueData(value.ValueData);
                    EnrichItem(item, command, true);
                    results.Add(item);
                }
            }
        }

        private void ScanLoadedUserSpecificValue(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, string relativePath, string valueName, RegistryViewKind view, ChangeCapability capability, CancellationToken cancellationToken)
        {
            foreach (var location in EnumerateAdditionalUserLocations(relativePath, view))
            {
                ScanSpecificValue(results, mechanismKey, mechanismName, location.Item1, valueName, capability, cancellationToken);
                var last = results.LastOrDefault();
                if (last != null && last.RegistryLocation != null && string.Equals(last.RegistryLocation.Path, location.Item1.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(last.RegistryValueName, valueName, StringComparison.OrdinalIgnoreCase))
                {
                    last.UserContext = location.Item2;
                }
            }
        }

        private void ScanCommandProcessorAutoRun(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var relativePath = @"Software\Microsoft\Command Processor";

            foreach (var view in RegistryHelper.GetViewsToScan())
            {
                cancellationToken.ThrowIfCancellationRequested();
                ScanSpecificValue(results, "commandProcessorAutoRun", "Command Processor AutoRun", new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = view, Path = relativePath }, "AutoRun", ChangeCapability.SafeApply, cancellationToken);
                ScanSpecificValue(results, "commandProcessorAutoRun", "Command Processor AutoRun", new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = view, Path = relativePath }, "AutoRun", ChangeCapability.SafeApply, cancellationToken);
                ScanLoadedUserSpecificValue(results, "commandProcessorAutoRun", "Command Processor AutoRun", relativePath, "AutoRun", view, ChangeCapability.SafeApply, cancellationToken);
            }
        }

        private void ScanRunOnceEx(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var relativePath = @"Software\Microsoft\Windows\CurrentVersion\RunOnceEx";

            foreach (var view in RegistryHelper.GetViewsToScan())
            {
                cancellationToken.ThrowIfCancellationRequested();
                ScanRunOnceExTree(results, new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = view, Path = relativePath }, "Aktueller Benutzer", cancellationToken);
                ScanRunOnceExTree(results, new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = view, Path = relativePath }, "Alle Benutzer / System", cancellationToken);

                foreach (var location in EnumerateAdditionalUserLocations(relativePath, view))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ScanRunOnceExTree(results, location.Item1, location.Item2, cancellationToken);
                }
            }
        }

        private void ScanRunOnceExTree(ICollection<AutorunItem> results, RegistryLocation root, string userContext, CancellationToken cancellationToken)
        {
            var pending = new Stack<RegistryLocation>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var current = pending.Pop();

                foreach (var value in registryHelper.EnumerateValues(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (ShouldSkipRunOnceExValue(value))
                    {
                        continue;
                    }

                    var command = RegistryHelper.FormatValueData(value.ValueData);
                    if (string.IsNullOrWhiteSpace(command))
                    {
                        continue;
                    }

                    var displayName = string.IsNullOrWhiteSpace(value.ValueName) ? "(Standard)" : value.ValueName;
                    var item = CreateBaseItem("runOnceEx", "RunOnceEx", displayName, current.ToString(), command, userContext, ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistryValue, true);
                    item.RegistryLocation = current;
                    item.RegistryValueName = value.ValueName;
                    item.RegistryValueKind = value.ValueKind.ToString();
                    item.SerializedValueData = registryHelper.SerializeValueData(value.ValueData);
                    EnrichItem(item, command, true);
                    BumpRiskAndRationale(item, 20, "RunOnceEx verwendet verschachtelte Registry-Unterzweige und wird nur berichtsbasiert behandelt.");
                    results.Add(item);
                }

                foreach (var subKey in registryHelper.GetSubKeyNames(current))
                {
                    pending.Push(new RegistryLocation { Hive = current.Hive, View = current.View, Path = current.Path + "\\" + subKey });
                }
            }
        }

        private void ScanAppCertDlls(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var location = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Control\Session Manager\AppCertDlls" };
            foreach (var value in registryHelper.EnumerateValues(location))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var command = RegistryHelper.FormatValueData(value.ValueData);
                if (string.IsNullOrWhiteSpace(command))
                {
                    command = value.ValueName;
                }

                if (string.IsNullOrWhiteSpace(command))
                {
                    continue;
                }

                var item = CreateBaseItem("appCertDlls", "AppCert DLLs", string.IsNullOrWhiteSpace(value.ValueName) ? PathHelper.SafeGetFileName(command) : value.ValueName, location.ToString(), command, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistryValue, true);
                item.RegistryLocation = location;
                item.RegistryValueName = value.ValueName;
                item.RegistryValueKind = value.ValueKind.ToString();
                item.SerializedValueData = registryHelper.SerializeValueData(value.ValueData);
                EnrichItem(item, command, true);
                BumpRiskAndRationale(item, 25, "AppCertDlls hängt sich in Prozessstarts ein und wird nur scan-only behandelt.");
                results.Add(item);
            }
        }

        private void ScanTerminalServerInstallRunValues(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, string subPath, CancellationToken cancellationToken)
        {
            var locations = RegistryHelper.GetViewsToScan()
                .Select(view => new RegistryLocation
                {
                    Hive = RegistryHiveName.LocalMachine,
                    View = view,
                    Path = @"Software\Microsoft\Windows NT\CurrentVersion\Terminal Server\Install\Software\Microsoft\Windows\CurrentVersion\" + subPath
                })
                .ToArray();

            ScanValueLocations(results, mechanismKey, mechanismName, locations, ChangeCapability.SafeApply, SuggestedActionKind.Disable, cancellationToken);
        }

        private void ScanBrowserHelperObjects(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            foreach (var hive in new[] { RegistryHiveName.CurrentUser, RegistryHiveName.LocalMachine })
            {
                foreach (var view in hive == RegistryHiveName.CurrentUser ? new[] { RegistryViewKind.Default } : RegistryHelper.GetViewsToScan())
                {
                    var root = new RegistryLocation { Hive = hive, View = view, Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Browser Helper Objects" };
                    foreach (var subKey in registryHelper.GetSubKeyNames(root))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var location = new RegistryLocation { Hive = root.Hive, View = root.View, Path = root.Path + "\\" + subKey };
                        var server = ResolveClsidServer(subKey);
                        var item = CreateBaseItem("browserHelperObjects", "Browser Helper Object", subKey, location.ToString(), server, GetUserContext(hive), ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                        EnrichItem(item, server, true);

                        var noExplorer = Convert.ToString(registryHelper.GetValue(location, "NoExplorer", string.Empty), CultureInfo.InvariantCulture);
                        var noInternetExplorer = Convert.ToString(registryHelper.GetValue(location, "NoInternetExplorer", string.Empty), CultureInfo.InvariantCulture);
                        if (!string.IsNullOrWhiteSpace(noExplorer) && !string.Equals(noExplorer, "0", StringComparison.OrdinalIgnoreCase))
                        {
                            BumpRiskAndRationale(item, 5, "BHO setzt NoExplorer und wird selektiv aktiviert.");
                        }

                        if (!string.IsNullOrWhiteSpace(noInternetExplorer) && !string.Equals(noInternetExplorer, "0", StringComparison.OrdinalIgnoreCase))
                        {
                            BumpRiskAndRationale(item, 5, "BHO setzt NoInternetExplorer und wirkt nur in Teilkontexten.");
                        }

                        BumpRiskAndRationale(item, 15, "Browser Helper Objects sind COM-Erweiterungen und werden nur berichtsbasiert behandelt.");
                        ApplyExplorerComRiskNormalization(item);
                        results.Add(item);
                    }
                }
            }
        }

        private void ScanPreviewHandlers(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            foreach (var hive in new[] { RegistryHiveName.CurrentUser, RegistryHiveName.LocalMachine })
            {
                foreach (var view in hive == RegistryHiveName.CurrentUser ? new[] { RegistryViewKind.Default } : RegistryHelper.GetViewsToScan())
                {
                    var location = new RegistryLocation { Hive = hive, View = view, Path = @"Software\Microsoft\Windows\CurrentVersion\PreviewHandlers" };
                    foreach (var value in registryHelper.EnumerateValues(location))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!LooksLikeClsid(value.ValueName))
                        {
                            continue;
                        }

                        var server = ResolveClsidServer(value.ValueName);
                        var displayName = RegistryHelper.FormatValueData(value.ValueData);
                        var item = CreateBaseItem("previewHandlers", "Preview Handler", string.IsNullOrWhiteSpace(displayName) ? value.ValueName : displayName, location.ToString(), server, GetUserContext(hive), ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistryValue, false);
                        item.RegistryLocation = location;
                        item.RegistryValueName = value.ValueName;
                        item.RegistryValueKind = value.ValueKind.ToString();
                        item.SerializedValueData = registryHelper.SerializeValueData(value.ValueData);
                        EnrichItem(item, server, true);
                        BumpRiskAndRationale(item, 15, "Preview Handler registriert sich als COM-basierte Vorschaukomponente und wird nur berichtsbasiert behandelt.");
                        ApplyExplorerComRiskNormalization(item);
                        results.Add(item);
                    }
                }
            }
        }

        private void ScanNamespaceExtensions(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            foreach (var hive in new[] { RegistryHiveName.CurrentUser, RegistryHiveName.LocalMachine })
            {
                foreach (var view in hive == RegistryHiveName.CurrentUser ? new[] { RegistryViewKind.Default } : RegistryHelper.GetViewsToScan())
                {
                    var roots = new[]
                    {
                        new RegistryLocation { Hive = hive, View = view, Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace" },
                        new RegistryLocation { Hive = hive, View = view, Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace" },
                        new RegistryLocation { Hive = hive, View = view, Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\ControlPanel\NameSpace" }
                    };

                    foreach (var root in roots)
                    {
                        foreach (var subKey in registryHelper.GetSubKeyNames(root))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (!LooksLikeClsid(subKey))
                            {
                                continue;
                            }

                            var location = new RegistryLocation { Hive = root.Hive, View = root.View, Path = root.Path + "\\" + subKey };
                            var server = ResolveClsidServer(subKey);
                            var displayName = Convert.ToString(registryHelper.GetValue(location, string.Empty, string.Empty), CultureInfo.InvariantCulture);
                            var item = CreateBaseItem("namespaceExtensions", "Namespace Extension", string.IsNullOrWhiteSpace(displayName) ? subKey : displayName, location.ToString(), server, GetUserContext(hive), ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                            item.RegistryLocation = location;
                            item.RegistryValueName = string.Empty;
                            item.RegistryValueKind = RegistryValueKind.String.ToString();
                            item.SerializedValueData = subKey;
                            EnrichItem(item, server, true);
                            BumpRiskAndRationale(item, 15, "Namespace Extension erweitert Explorer-Navigations- oder Desktopflächen und wird nur berichtsbasiert behandelt.");
                            ApplyExplorerComRiskNormalization(item);
                            results.Add(item);
                        }
                    }
                }
            }
        }

        private void ScanShellExtensionsApproved(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            foreach (var hive in new[] { RegistryHiveName.CurrentUser, RegistryHiveName.LocalMachine })
            {
                foreach (var view in hive == RegistryHiveName.CurrentUser ? new[] { RegistryViewKind.Default } : RegistryHelper.GetViewsToScan())
                {
                    var location = new RegistryLocation { Hive = hive, View = view, Path = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved" };
                    foreach (var value in registryHelper.EnumerateValues(location))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!LooksLikeClsid(value.ValueName))
                        {
                            continue;
                        }

                        var server = ResolveClsidServer(value.ValueName);
                        var displayName = RegistryHelper.FormatValueData(value.ValueData);
                        var item = CreateBaseItem("shellExtensionsApproved", "Shell Extensions Approved", string.IsNullOrWhiteSpace(displayName) ? value.ValueName : displayName, location.ToString(), server, GetUserContext(hive), ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistryValue, false);
                        item.RegistryLocation = location;
                        item.RegistryValueName = value.ValueName;
                        item.RegistryValueKind = value.ValueKind.ToString();
                        item.SerializedValueData = registryHelper.SerializeValueData(value.ValueData);
                        EnrichItem(item, server, true);
                        BumpRiskAndRationale(item, 15, "Approved-Shell-Extension referenziert eine COM-Erweiterung und wird nur berichtsbasiert behandelt.");
                        ApplyExplorerComRiskNormalization(item);
                        results.Add(item);
                    }
                }
            }
        }

        private void ScanExplorerBars(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            foreach (var hive in new[] { RegistryHiveName.CurrentUser, RegistryHiveName.LocalMachine })
            {
                foreach (var view in hive == RegistryHiveName.CurrentUser ? new[] { RegistryViewKind.Default } : RegistryHelper.GetViewsToScan())
                {
                    var root = new RegistryLocation { Hive = hive, View = view, Path = @"Software\Microsoft\Internet Explorer\Explorer Bars" };
                    foreach (var subKey in registryHelper.GetSubKeyNames(root))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!LooksLikeClsid(subKey))
                        {
                            continue;
                        }

                        var location = new RegistryLocation { Hive = root.Hive, View = root.View, Path = root.Path + "\\" + subKey };
                        var server = ResolveClsidServer(subKey);
                        var bandName = Convert.ToString(registryHelper.GetValue(location, "BandCLSID", string.Empty), CultureInfo.InvariantCulture);
                        var item = CreateBaseItem("explorerBars", "Explorer Bars", string.IsNullOrWhiteSpace(bandName) ? subKey : bandName, location.ToString(), server, GetUserContext(hive), ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                        EnrichItem(item, server, true);
                        BumpRiskAndRationale(item, 15, "Explorer Bar ist eine COM-basierte Shell-Erweiterung und wird nur berichtsbasiert behandelt.");
                        ApplyExplorerComRiskNormalization(item);
                        results.Add(item);
                    }
                }
            }
        }

        private void ScanContextMenuHandlers(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var roots = new[]
            {
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"*\shellex\ContextMenuHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"AllFileSystemObjects\shellex\ContextMenuHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Directory\shellex\ContextMenuHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Directory\Background\shellex\ContextMenuHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Drive\shellex\ContextMenuHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Folder\shellex\ContextMenuHandlers" }, "Klassenregistrierung")
            };

            ScanClsidSubKeyRegistrations(results, "contextMenuHandlers", "Context Menu Handler", roots, "Context Menu Handler bindet sich in Explorer-Kontextmenüs ein und wird nur berichtsbasiert behandelt.", cancellationToken);
        }

        private void ScanIconOverlayHandlers(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var roots = new List<Tuple<RegistryLocation, string>>
            {
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\ShellIconOverlayIdentifiers" }, "Aktueller Benutzer")
            };

            foreach (var view in RegistryHelper.GetViewsToScan())
            {
                roots.Add(Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = view, Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\ShellIconOverlayIdentifiers" }, "Alle Benutzer / System"));
            }

            ScanClsidSubKeyRegistrations(results, "iconOverlayHandlers", "Icon Overlay Handler", roots, "Icon Overlay Handler beeinflusst Explorer-Overlays und wird nur berichtsbasiert behandelt.", cancellationToken);
        }

        private void ScanCopyHookHandlers(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var roots = new[]
            {
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Directory\shellex\CopyHookHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Drive\shellex\CopyHookHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Folder\shellex\CopyHookHandlers" }, "Klassenregistrierung")
            };

            ScanClsidSubKeyRegistrations(results, "copyHookHandlers", "Copy Hook Handler", roots, "Copy Hook Handler greift in Explorer-Kopier- und Verschiebevorgänge ein und wird nur berichtsbasiert behandelt.", cancellationToken);
        }

        private void ScanPropertySheetHandlers(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var roots = new[]
            {
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"*\shellex\PropertySheetHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"AllFileSystemObjects\shellex\PropertySheetHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Directory\shellex\PropertySheetHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Drive\shellex\PropertySheetHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Folder\shellex\PropertySheetHandlers" }, "Klassenregistrierung")
            };

            ScanClsidSubKeyRegistrations(results, "propertySheetHandlers", "Property Sheet Handler", roots, "Property Sheet Handler erweitert Explorer-Eigenschaftsdialoge und wird nur berichtsbasiert behandelt.", cancellationToken);
        }

        private void ScanDragDropHandlers(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var roots = new[]
            {
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"*\shellex\DragDropHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"AllFileSystemObjects\shellex\DragDropHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Directory\shellex\DragDropHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Drive\shellex\DragDropHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Folder\shellex\DragDropHandlers" }, "Klassenregistrierung")
            };

            ScanClsidSubKeyRegistrations(results, "dragDropHandlers", "DragDrop Handler", roots, "DragDrop Handler greift in Explorer-Zieh- und Ablegevorgänge ein und wird nur berichtsbasiert behandelt.", cancellationToken);
        }

        private void ScanColumnHandlers(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var roots = new[]
            {
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Directory\shellex\ColumnHandlers" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Folder\shellex\ColumnHandlers" }, "Klassenregistrierung")
            };

            ScanClsidSubKeyRegistrations(results, "columnHandlers", "Column Handler", roots, "Column Handler erweitert Explorer-Spalten und wird nur berichtsbasiert behandelt.", cancellationToken);
        }

        private void ScanExplorerVerbHandlers(ICollection<AutorunItem> results, CancellationToken cancellationToken)
        {
            var roots = new[]
            {
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"*\shell" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"AllFileSystemObjects\shell" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Directory\shell" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Directory\Background\shell" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"DesktopBackground\Shell" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Drive\shell" }, "Klassenregistrierung"),
                Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = @"Folder\shell" }, "Klassenregistrierung")
            };

            foreach (var root in roots)
            {
                foreach (var subKey in registryHelper.GetSubKeyNames(root.Item1))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var location = new RegistryLocation { Hive = root.Item1.Hive, View = root.Item1.View, Path = root.Item1.Path + "\\" + subKey };
                    ScanExplorerVerbHandlerKey(results, location, subKey, root.Item2, "Direktes Shell-Verb", new HashSet<string>(StringComparer.OrdinalIgnoreCase), 0, cancellationToken);
                }
            }
        }

        private void ScanExplorerVerbHandlerKey(ICollection<AutorunItem> results, RegistryLocation location, string verbName, string userContext, string resolutionSource, ISet<string> recursionTrail, int depth, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (location == null || depth > 4)
            {
                return;
            }

            var recursionKey = location.ToString();
            if (!recursionTrail.Add(recursionKey))
            {
                return;
            }

            try
            {
                ScanExplorerVerbHandlerValue(results, location, verbName, userContext, "ExplorerCommandHandler", resolutionSource, cancellationToken);
                ScanExplorerVerbHandlerValue(results, location, verbName, userContext, "DelegateExecute", resolutionSource, cancellationToken);
                ScanExplorerVerbHandlerValue(results, location, verbName, userContext, "CommandStateHandler", resolutionSource, cancellationToken);

                foreach (var extendedRoot in ResolveExtendedSubCommandsKeyRoots(location))
                {
                    foreach (var subKey in registryHelper.GetSubKeyNames(extendedRoot.Item1))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var childLocation = new RegistryLocation { Hive = extendedRoot.Item1.Hive, View = extendedRoot.Item1.View, Path = extendedRoot.Item1.Path + "\\" + subKey };
                        ScanExplorerVerbHandlerKey(results, childLocation, subKey, extendedRoot.Item2, resolutionSource + " -> ExtendedSubCommandsKey", recursionTrail, depth + 1, cancellationToken);
                    }
                }

                foreach (var commandStoreLocation in ResolveCommandStoreSubCommandLocations(location))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ScanExplorerVerbHandlerKey(results, commandStoreLocation.Item1, GetRegistryLeafName(commandStoreLocation.Item1.Path), commandStoreLocation.Item2, resolutionSource + " -> CommandStore", recursionTrail, depth + 1, cancellationToken);
                }
            }
            finally
            {
                recursionTrail.Remove(recursionKey);
            }
        }

        private void ScanExplorerVerbHandlerValue(ICollection<AutorunItem> results, RegistryLocation location, string verbName, string userContext, string valueName, string resolutionSource, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var clsid = Convert.ToString(registryHelper.GetValue(location, valueName, string.Empty), CultureInfo.InvariantCulture);
            if (!LooksLikeClsid(clsid))
            {
                return;
            }

            var server = ResolveClsidServer(clsid);
            var displayName = Convert.ToString(registryHelper.GetValue(location, "MUIVerb", string.Empty), CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = Convert.ToString(registryHelper.GetValue(location, string.Empty, string.Empty), CultureInfo.InvariantCulture);
            }

            var itemName = string.IsNullOrWhiteSpace(displayName)
                ? string.Format(CultureInfo.InvariantCulture, "{0} [{1}]", verbName, valueName)
                : string.Format(CultureInfo.InvariantCulture, "{0} [{1}]", displayName, valueName);

            var item = CreateBaseItem("explorerVerbHandlers", "Explorer Verb Handler", itemName, location.ToString(), server, userContext, ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistryValue, false);
            item.RegistryLocation = location;
            item.RegistryValueName = valueName;
            item.RegistryValueKind = (registryHelper.GetValueKind(location, valueName) ?? RegistryValueKind.String).ToString();
            item.SerializedValueData = clsid;
            item.Details = string.Format(CultureInfo.InvariantCulture, "Verb: {0}; Registry-Wert: {1}; Auflösung: {2}; CLSID: {3}", verbName, valueName, resolutionSource, clsid);
            EnrichItem(item, server, true);
            BumpRiskAndRationale(item, 15, "Explorer-Verb-Handler bindet sich über COM-Werte wie DelegateExecute oder ExplorerCommandHandler in Shell-Verben ein und wird nur berichtsbasiert behandelt.");
            ApplyExplorerVerbHandlerRiskHeuristics(item, location, verbName, valueName, resolutionSource);
            ApplyExplorerComRiskNormalization(item);
            results.Add(item);
        }

        private IEnumerable<Tuple<RegistryLocation, string>> ResolveExtendedSubCommandsKeyRoots(RegistryLocation location)
        {
            var extendedSubCommandsKey = Convert.ToString(registryHelper.GetValue(location, "ExtendedSubCommandsKey", string.Empty), CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(extendedSubCommandsKey))
            {
                yield break;
            }

            foreach (var candidatePath in BuildExtendedSubCommandsKeyCandidates(extendedSubCommandsKey))
            {
                var candidateLocation = new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = candidatePath };
                if (RegistryLocationHasContent(candidateLocation))
                {
                    yield return Tuple.Create(candidateLocation, "Klassenregistrierung");
                }
            }
        }

        private IEnumerable<Tuple<RegistryLocation, string>> ResolveCommandStoreSubCommandLocations(RegistryLocation location)
        {
            var subCommands = Convert.ToString(registryHelper.GetValue(location, "SubCommands", string.Empty), CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(subCommands))
            {
                yield break;
            }

            foreach (var token in subCommands.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(value => value.Trim()).Where(value => !string.IsNullOrWhiteSpace(value)))
            {
                foreach (var candidate in BuildCommandStoreLocationCandidates(token))
                {
                    if (RegistryLocationHasContent(candidate.Item1))
                    {
                        yield return candidate;
                    }
                }
            }
        }

        private IEnumerable<string> BuildExtendedSubCommandsKeyCandidates(string rawPath)
        {
            var normalized = NormalizeRegistryPath(rawPath);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                yield break;
            }

            yield return normalized;

            if (!normalized.EndsWith("\\shell", StringComparison.OrdinalIgnoreCase))
            {
                yield return normalized + "\\shell";
            }
        }

        private IEnumerable<Tuple<RegistryLocation, string>> BuildCommandStoreLocationCandidates(string token)
        {
            var normalized = NormalizeRegistryPath(token);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                yield break;
            }

            if (normalized.StartsWith(@"Software\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\", StringComparison.OrdinalIgnoreCase))
            {
                yield return Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = normalized }, GetUserContext(RegistryHiveName.CurrentUser));
                foreach (var view in RegistryHelper.GetViewsToScan())
                {
                    yield return Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = view, Path = normalized }, GetUserContext(RegistryHiveName.LocalMachine));
                }

                yield break;
            }

            if (normalized.StartsWith(@"CommandStore\shell\", StringComparison.OrdinalIgnoreCase))
            {
                yield return Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.ClassesRoot, View = RegistryViewKind.Default, Path = normalized }, "Klassenregistrierung");
                yield break;
            }

            yield return Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.CurrentUser, View = RegistryViewKind.Default, Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\" + normalized }, GetUserContext(RegistryHiveName.CurrentUser));
            foreach (var view in RegistryHelper.GetViewsToScan())
            {
                yield return Tuple.Create(new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = view, Path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\" + normalized }, GetUserContext(RegistryHiveName.LocalMachine));
            }
        }

        private void ApplyExplorerVerbHandlerRiskHeuristics(AutorunItem item, RegistryLocation location, string verbName, string valueName, string resolutionSource)
        {
            if (item == null || location == null)
            {
                return;
            }

            var normalizedPath = PathHelper.NormalizeExecutablePath(item.TargetCommand);
            if (!string.IsNullOrWhiteSpace(resolutionSource) && resolutionSource.IndexOf("ExtendedSubCommandsKey", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                BumpRiskAndRationale(item, 5, "Shell-Verb wird indirekt über ExtendedSubCommandsKey aufgelöst.");
            }

            if (!string.IsNullOrWhiteSpace(resolutionSource) && resolutionSource.IndexOf("CommandStore", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                BumpRiskAndRationale(item, 5, "Shell-Verb wird indirekt über den Explorer-CommandStore referenziert.");
            }

            if (IsUnusualExplorerComServerPath(normalizedPath))
            {
                BumpRiskAndRationale(item, 10, "CLSID-Serverpfad des Explorer-Verb-Handlers liegt außerhalb typischer Windows- oder Programmordner.");
            }

            if (UsesUntypicalComServerExtension(normalizedPath))
            {
                BumpRiskAndRationale(item, 5, "CLSID-Server nutzt eine für Explorer-Verb-Handler untypische Dateierweiterung.");
            }

            if (!string.Equals(valueName, "DelegateExecute", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(normalizedPath))
            {
                BumpRiskAndRationale(item, 12, "DelegateExecute-CLSID ließ sich nicht in einen lokalen COM-Server auflösen.");
            }
            else if (IsHighInterestExplorerVerb(verbName)
                && (!PathHelper.IsPotentiallySystemBinary(normalizedPath)
                    || !string.Equals(item.SignatureStatus, SignatureState.Valid.ToString(), StringComparison.OrdinalIgnoreCase)))
            {
                BumpRiskAndRationale(item, 10, "DelegateExecute hängt an einem häufig missbrauchten Shell-Verb und verweist nicht auf einen klar vertrauenswürdigen COM-Server.");
            }

            var commandLocation = new RegistryLocation { Hive = location.Hive, View = location.View, Path = location.Path + "\\command" };
            var fallbackCommand = Convert.ToString(registryHelper.GetValue(commandLocation, string.Empty, string.Empty), CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(fallbackCommand))
            {
                return;
            }

            item.Details = AppendDetail(item.Details, "Command-Fallback: " + fallbackCommand);
            if (LooksLikeScriptHost(fallbackCommand) || IsNetworkPath(fallbackCommand) || ContainsSuspiciousCommandTokens(fallbackCommand))
            {
                BumpRiskAndRationale(item, 15, "DelegateExecute kombiniert COM-Handler mit einem auffälligen Command-Fallback.");
                return;
            }

            var fallbackPath = PathHelper.NormalizeExecutablePath(fallbackCommand);
            if (IsUnusualExplorerComServerPath(fallbackPath) || IsSuspiciousUserWritablePath(fallbackPath))
            {
                BumpRiskAndRationale(item, 10, "DelegateExecute kombiniert COM-Handler mit einem Command-Fallback außerhalb typischer Systempfade.");
            }
        }

        private bool RegistryLocationHasContent(RegistryLocation location)
        {
            return registryHelper.EnumerateValues(location).Any() || registryHelper.GetSubKeyNames(location).Any();
        }

        private static string NormalizeRegistryPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var normalized = path.Trim().Trim('"');
            if (normalized.StartsWith(@"HKEY_CLASSES_ROOT\", StringComparison.OrdinalIgnoreCase))
            {
                return normalized.Substring("HKEY_CLASSES_ROOT\\".Length);
            }

            if (normalized.StartsWith(@"HKCR\", StringComparison.OrdinalIgnoreCase))
            {
                return normalized.Substring("HKCR\\".Length);
            }

            return normalized;
        }

        private static string GetRegistryLeafName(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var lastSeparator = path.LastIndexOf('\\');
            return lastSeparator >= 0 && lastSeparator + 1 < path.Length ? path.Substring(lastSeparator + 1) : path;
        }

        private static bool IsHighInterestExplorerVerb(string verbName)
        {
            return ContainsAny(verbName, new[] { "open", "runas", "opennewwindow", "opennewprocess", "cmd" });
        }

        private static bool IsUnusualExplorerComServerPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var normalized = PathHelper.NormalizeExecutablePath(path);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return false;
            }

            return IsNetworkPath(normalized)
                || IsSuspiciousUserWritablePath(normalized)
                || HasAlternateDataStreamSyntax(normalized)
                || !PathHelper.IsPotentiallySystemBinary(normalized);
        }

        private static bool UsesUntypicalComServerExtension(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var extension = PathHelper.SafeGetExtension(path);
            return !string.Equals(extension, ".dll", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".ocx", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".cpl", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".com", StringComparison.OrdinalIgnoreCase);
        }

        private static string AppendDetail(string existing, string detail)
        {
            if (string.IsNullOrWhiteSpace(detail))
            {
                return existing ?? string.Empty;
            }

            return string.IsNullOrWhiteSpace(existing) ? detail : existing + "; " + detail;
        }

        private void ScanClsidSubKeyRegistrations(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, IEnumerable<Tuple<RegistryLocation, string>> roots, string rationale, CancellationToken cancellationToken)
        {
            foreach (var root in roots)
            {
                foreach (var subKey in registryHelper.GetSubKeyNames(root.Item1))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var location = new RegistryLocation { Hive = root.Item1.Hive, View = root.Item1.View, Path = root.Item1.Path + "\\" + subKey };
                    var clsid = Convert.ToString(registryHelper.GetValue(location, string.Empty, string.Empty), CultureInfo.InvariantCulture);
                    if (string.IsNullOrWhiteSpace(clsid) && LooksLikeClsid(subKey))
                    {
                        clsid = subKey;
                    }

                    if (!LooksLikeClsid(clsid))
                    {
                        continue;
                    }

                    var server = ResolveClsidServer(clsid);
                    var item = CreateBaseItem(mechanismKey, mechanismName, subKey, location.ToString(), server, root.Item2, ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistrySubKey, false);
                    item.RegistryLocation = location;
                    item.RegistryValueName = string.Empty;
                    item.RegistryValueKind = RegistryValueKind.String.ToString();
                    item.SerializedValueData = clsid;
                    EnrichItem(item, server, true);
                    BumpRiskAndRationale(item, 15, rationale);
                    ApplyExplorerComRiskNormalization(item);
                    results.Add(item);
                }
            }
        }

        private void ScanValueLocations(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, IEnumerable<RegistryLocation> locations, ChangeCapability capability, SuggestedActionKind action, CancellationToken cancellationToken)
        {
            foreach (var location in locations)
            {
                foreach (var value in registryHelper.EnumerateValues(location))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(value.ValueName))
                    {
                        continue;
                    }

                    var command = RegistryHelper.FormatValueData(value.ValueData);
                    var item = CreateBaseItem(mechanismKey, mechanismName, value.ValueName, location.ToString(), command, GetUserContext(location.Hive), capability, action, AutorunItemType.RegistryValue, false);
                    item.RegistryLocation = location;
                    item.RegistryValueName = value.ValueName;
                    item.RegistryValueKind = value.ValueKind.ToString();
                    item.SerializedValueData = registryHelper.SerializeValueData(value.ValueData);
                    EnrichItem(item, command, true);
                    results.Add(item);
                }
            }
        }

        private void ScanSpecificValue(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, RegistryLocation location, string valueName, ChangeCapability capability, CancellationToken cancellationToken, Func<object, bool> includePredicate = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = registryHelper.GetValue(location, valueName, null);
            if (value == null || (includePredicate != null && !includePredicate(value)))
            {
                return;
            }

            var kind = registryHelper.GetValueKind(location, valueName) ?? RegistryValueKind.String;
            var command = RegistryHelper.FormatValueData(value);
            if (string.IsNullOrWhiteSpace(command))
            {
                return;
            }

            var item = CreateBaseItem(mechanismKey, mechanismName, valueName, location.ToString(), command, GetUserContext(location.Hive), capability, capability == ChangeCapability.SafeApply ? SuggestedActionKind.Disable : SuggestedActionKind.ReviewManually, AutorunItemType.RegistryValue, false);
            item.RegistryLocation = location;
            item.RegistryValueName = valueName;
            item.RegistryValueKind = kind.ToString();
            item.SerializedValueData = registryHelper.SerializeValueData(value);
            EnrichItem(item, command, true);
            results.Add(item);
        }

        private void ScanRegistrySubKeyValuePairs(ICollection<AutorunItem> results, string rootPath, string mechanismKey, string mechanismName, string valueName, ChangeCapability capability, CancellationToken cancellationToken)
        {
            foreach (var view in RegistryHelper.GetViewsToScan())
            {
                var root = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = view, Path = rootPath };
                foreach (var subKey in registryHelper.GetSubKeyNames(root))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var location = new RegistryLocation { Hive = root.Hive, View = root.View, Path = root.Path + "\\" + subKey };
                    var value = Convert.ToString(registryHelper.GetValue(location, valueName, string.Empty), CultureInfo.InvariantCulture);
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        continue;
                    }

                    var item = CreateBaseItem(mechanismKey, mechanismName, subKey, location.ToString(), value, "System", capability, capability == ChangeCapability.SafeApply ? SuggestedActionKind.Disable : SuggestedActionKind.ReviewManually, AutorunItemType.RegistryValue, false);
                    item.RegistryLocation = location;
                    item.RegistryValueName = valueName;
                    item.RegistryValueKind = RegistryValueKind.String.ToString();
                    item.SerializedValueData = value;
                    EnrichItem(item, value, true);
                    results.Add(item);
                }
            }
        }

        private void ScanClsidValueList(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, string path, CancellationToken cancellationToken)
        {
            foreach (var hive in new[] { RegistryHiveName.CurrentUser, RegistryHiveName.LocalMachine })
            {
                foreach (var view in hive == RegistryHiveName.CurrentUser ? new[] { RegistryViewKind.Default } : RegistryHelper.GetViewsToScan())
                {
                    var location = new RegistryLocation { Hive = hive, View = view, Path = path };
                    foreach (var value in registryHelper.EnumerateValues(location))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var clsid = Convert.ToString(value.ValueData, CultureInfo.InvariantCulture);
                        var server = ResolveClsidServer(clsid);
                        var item = CreateBaseItem(mechanismKey, mechanismName, string.IsNullOrWhiteSpace(value.ValueName) ? clsid : value.ValueName, location.ToString(), server, GetUserContext(hive), ChangeCapability.SafeApply, SuggestedActionKind.Disable, AutorunItemType.RegistryValue, false);
                        item.RegistryLocation = location;
                        item.RegistryValueName = value.ValueName;
                        item.RegistryValueKind = value.ValueKind.ToString();
                        item.SerializedValueData = registryHelper.SerializeValueData(value.ValueData);
                        EnrichItem(item, server, true);
                        ApplyExplorerComRiskNormalization(item);
                        results.Add(item);
                    }
                }
            }
        }

        private void ScanMultiStringValue(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, RegistryLocation location, string valueName, CancellationToken cancellationToken)
        {
            var values = registryHelper.GetValue(location, valueName, null) as string[];
            if (values == null)
            {
                return;
            }

            foreach (var entry in values.Where(value => !string.IsNullOrWhiteSpace(value)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = CreateBaseItem(mechanismKey, mechanismName, valueName, location.ToString(), entry, "System", ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.RegistryMultiStringEntry, true);
                item.RegistryLocation = location;
                item.RegistryValueName = valueName;
                item.RegistryValueKind = RegistryValueKind.MultiString.ToString();
                item.SerializedValueData = entry;
                EnrichItem(item, entry, false);
                results.Add(item);
            }
        }

        private void ScanStartupApprovedLocation(ICollection<AutorunItem> results, string mechanismKey, string mechanismName, RegistryLocation location, string userContext, AutorunItemType itemType)
        {
            foreach (var value in registryHelper.EnumerateValues(location))
            {
                var data = value.ValueData as byte[];
                var status = data != null && data.Length > 0 ? data[0] : (byte)0;
                var item = CreateBaseItem(mechanismKey, mechanismName, value.ValueName, location.ToString(), BitConverter.ToString(data ?? new byte[0]), userContext, ChangeCapability.SafeApply, SuggestedActionKind.Disable, itemType, false);
                item.RegistryLocation = location;
                item.RegistryValueName = value.ValueName;
                item.RegistryValueKind = value.ValueKind.ToString();
                item.SerializedValueData = registryHelper.SerializeValueData(value.ValueData);
                item.StartType = status == 3 ? "Disabled" : "Enabled";
                item.Status = status == 3 ? "Bereits deaktiviert" : "Aktiv";
                item.SignatureStatus = "Nicht anwendbar";
                item.Publisher = string.Empty;
                item.RiskScore = status == 3 ? 5 : 20;
                if (itemType == AutorunItemType.AppxStartupTask)
                {
                    BumpRiskAndRationale(item, 10, "AppX-StartupTask wird über Explorer-Statuswert gesteuert und sollte mit Paketkontext geprüft werden.");
                }

                results.Add(item);
            }
        }

        private void ScanGroupPolicyScriptFolders(ICollection<AutorunItem> results, ISet<string> selected, CancellationToken cancellationToken)
        {
            var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var scriptFolders = new[]
            {
                Tuple.Create("logonScripts", "Gruppenrichtlinie Logon Script-Datei", Path.Combine(windowsDirectory, "System32", "GroupPolicy", "User", "Scripts", "Logon"), "Gruppenrichtlinie Benutzer"),
                Tuple.Create("gpScripts", "Gruppenrichtlinie Startup Script-Datei", Path.Combine(windowsDirectory, "System32", "GroupPolicy", "Machine", "Scripts", "Startup"), "Gruppenrichtlinie Computer")
            };

            foreach (var folder in scriptFolders)
            {
                if (!selected.Contains(folder.Item1) || !PathHelper.SafeDirectoryExists(folder.Item3))
                {
                    continue;
                }

                foreach (var file in PathHelper.SafeEnumerateFiles(folder.Item3, "*", SearchOption.AllDirectories).Where(IsInterestingPolicyScriptArtifact))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var item = CreateBaseItem(folder.Item1, folder.Item2, PathHelper.SafeGetFileName(file), file, file, folder.Item4, ChangeCapability.ScanOnly, SuggestedActionKind.ReviewManually, AutorunItemType.StartupFolderFile, false);
                    item.OriginalFilePath = file;
                    item.StartType = "PolicyFile";
                    EnrichItem(item, file, true);
                    BumpRiskAndRationale(item, 10, "Dateisystembasierte Gruppenrichtlinien-Skripte wurden zusätzlich zum Registry-Zweig gefunden.");
                    results.Add(item);
                }
            }
        }

        private AutorunItem CreateBaseItem(string mechanismKey, string mechanismName, string name, string sourcePath, string targetCommand, string userContext, ChangeCapability capability, SuggestedActionKind actionKind, AutorunItemType itemType, bool highRisk)
        {
            return new AutorunItem
            {
                Category = ScanCategory.Autorun,
                MechanismKey = mechanismKey,
                Mechanism = mechanismName,
                Name = name,
                SourcePath = sourcePath,
                TargetCommand = targetCommand,
                UserContext = userContext,
                StartType = string.Empty,
                Status = capability == ChangeCapability.SafeApply ? "Gefunden" : "Nur Bericht",
                SuggestedAction = actionKind.ToString(),
                ChangeCapability = capability,
                Details = string.Empty,
                Rationale = capability == ChangeCapability.SafeApply ? "Automatische reversible Deaktivierung wird unterstützt." : "Dieser Mechanismus wird nur scan-/report-basiert behandelt.",
                ItemType = itemType,
                HighRiskChange = highRisk
            };
        }

        private void EnrichItem(AutorunItem item, string candidatePathOrCommand, bool obscureMechanism)
        {
            var candidatePath = PathHelper.NormalizeExecutablePath(candidatePathOrCommand);
            var risk = obscureMechanism ? 20 : 10;
            var rationaleParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(item.Rationale))
            {
                rationaleParts.Add(item.Rationale.Trim());
            }

            if (item.Hidden)
            {
                risk += 15;
                rationaleParts.Add("Eintrag ist versteckt.");
            }

            if (item.HighRiskChange)
            {
                risk += 10;
                rationaleParts.Add("Mechanismus gilt als besonders heikel.");
            }

            if (LooksLikeScriptHost(candidatePathOrCommand))
            {
                risk += 15;
                rationaleParts.Add("Befehl nutzt Skript- oder LOLBin-Host.");
            }

            if (IsNetworkPath(candidatePathOrCommand))
            {
                risk += 20;
                rationaleParts.Add("Befehl verweist auf einen Netzwerkpfad.");
            }

            if (ContainsSuspiciousCommandTokens(candidatePathOrCommand))
            {
                risk += 20;
                rationaleParts.Add("Befehl enthält Download- oder Encoded-Command-Merkmale.");
            }

            if (!string.IsNullOrWhiteSpace(candidatePath) && PathHelper.SafeFileExists(candidatePath))
            {
                item.Sha256 = HashHelper.ComputeSha256(candidatePath);

                if (CanVerifySignature(candidatePath))
                {
                    var verification = signatureVerifier.VerifyFile(candidatePath);
                    item.SignatureStatus = verification.State.ToString();
                    item.Publisher = verification.Publisher ?? string.Empty;

                    if (verification.State == SignatureState.Unsigned || verification.State == SignatureState.Invalid || verification.State == SignatureState.HeuristicTestSigned || verification.State == SignatureState.Error)
                    {
                        risk += 25;
                        rationaleParts.Add("Digitale Signatur ist fehlend, ungültig oder test-signiert.");
                    }
                }
                else
                {
                    item.SignatureStatus = "Nicht-PE oder Skriptdatei";
                    item.Publisher = string.Empty;
                }

                if (IsSuspiciousUserWritablePath(candidatePath))
                {
                    risk += 15;
                    rationaleParts.Add("Datei liegt in einem benutzerbeschreibbaren oder temporären Pfad.");
                }

                if (HasAlternateDataStreamSyntax(candidatePath))
                {
                    risk += 25;
                    rationaleParts.Add("Pfad enthält eine zusätzliche Stream-Syntax.");
                }

                if (MimicsSystemBinaryOutsideWindowsPath(candidatePath))
                {
                    risk += 25;
                    rationaleParts.Add("Dateiname ähnelt einer Systembinärdatei außerhalb des Windows-Pfads.");
                }

                if (IsUserProfilePathInSystemContext(item, candidatePath))
                {
                    risk += 10;
                    rationaleParts.Add("System- oder globaler Kontext verweist in einen Benutzerprofilpfad.");
                }

                if (!PathHelper.IsPotentiallySystemBinary(candidatePath))
                {
                    risk += 10;
                    rationaleParts.Add("Datei liegt außerhalb typischer System- oder Programmpfade.");
                }
            }
            else
            {
                item.SignatureStatus = string.IsNullOrWhiteSpace(candidatePathOrCommand) ? "Nicht anwendbar" : "Datei fehlt oder nicht auflösbar";
                item.Publisher = string.Empty;
                item.Sha256 = string.Empty;
                if (!string.IsNullOrWhiteSpace(candidatePathOrCommand))
                {
                    risk += 20;
                    rationaleParts.Add("Zieldatei fehlt oder ist nicht direkt auflösbar.");
                }
            }

            item.RiskScore = Math.Max(0, Math.Min(100, risk));
            item.Rationale = string.Join(" ", rationaleParts.Where(part => !string.IsNullOrWhiteSpace(part)).Distinct());
        }

        private static ScanProgressInfo Stage(int stage, int stages, string message)
        {
            return new ScanProgressInfo
            {
                Stage = "Scan",
                Message = message,
                Percent = (int)Math.Min(100, Math.Round((double)stage * 100.0 / stages, MidpointRounding.AwayFromZero))
            };
        }

        private static string GetUserContext(RegistryHiveName hive)
        {
            return hive == RegistryHiveName.CurrentUser ? "Aktueller Benutzer" : "Alle Benutzer / System";
        }

        private IEnumerable<Tuple<RegistryLocation, string>> EnumerateAdditionalUserLocations(string relativePath, RegistryViewKind view)
        {
            var currentSid = GetCurrentUserSid();
            foreach (var subKey in Registry.Users.GetSubKeyNames())
            {
                if (!IsLoadedInteractiveUserSid(subKey) || string.Equals(subKey, currentSid, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                yield return Tuple.Create(
                    new RegistryLocation { Hive = RegistryHiveName.Users, View = view, Path = subKey + "\\" + relativePath },
                    ResolveUserContextFromSid(subKey));
            }
        }

        private static string GetCurrentUserSid()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    return identity.User == null ? string.Empty : identity.User.Value;
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool IsLoadedInteractiveUserSid(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.Equals(value, ".DEFAULT", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "S-1-5-18", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "S-1-5-19", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "S-1-5-20", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return value.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) || value.StartsWith("S-1-12-1-", StringComparison.OrdinalIgnoreCase);
        }

        private static string ResolveUserContextFromSid(string sid)
        {
            try
            {
                var identifier = new SecurityIdentifier(sid);
                return identifier.Translate(typeof(NTAccount)).Value;
            }
            catch
            {
                return "Geladener Benutzer " + sid;
            }
        }

        private static bool IsInterestingPolicyScriptArtifact(string path)
        {
            var extension = PathHelper.SafeGetExtension(path);
            if (string.Equals(PathHelper.SafeGetFileName(path), "scripts.ini", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return string.Equals(extension, ".bat", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".ps1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".vbs", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".js", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".wsf", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase);
        }

        private static bool CanVerifySignature(string path)
        {
            var extension = PathHelper.SafeGetExtension(path);
            return string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".dll", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".sys", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".ocx", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".scr", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".cpl", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".com", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsExplorerComMechanism(string mechanismKey)
        {
            return !string.IsNullOrWhiteSpace(mechanismKey) && ExplorerComMechanismKeys.Contains(mechanismKey);
        }

        private static bool IsMicrosoftPublisher(string publisher)
        {
            return !string.IsNullOrWhiteSpace(publisher) && publisher.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ContainsAny(string value, IEnumerable<string> fragments)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return fragments.Any(fragment => value.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool IsDropboxShellExtension(string publisher, string path)
        {
            return ContainsAny(publisher, new[] { "Dropbox" })
                && ContainsAny(path, new[] { "DropboxExt", "DropboxShell", "Dropbox" });
        }

        private static bool IsBoxShellExtension(string publisher, string path)
        {
            return ContainsAny(publisher, new[] { "Box" })
                && ContainsAny(path, new[] { "BoxShell", "Box" });
        }

        private static bool IsGoogleDriveShellExtension(string publisher, string path)
        {
            return ContainsAny(publisher, new[] { "Google" })
                && ContainsAny(path, new[] { "GoogleDrive", "DriveFS", "Google" });
        }

        private static bool IsTortoiseShellExtension(string publisher, string path)
        {
            return ContainsAny(publisher, new[] { "Tortoise" })
                && ContainsAny(path, new[] { "Tortoise", "TSVN", "TGit", "TortoiseProc" });
        }

        private static bool IsAdobeShellExtension(string publisher, string path)
        {
            return ContainsAny(publisher, new[] { "Adobe" })
                && ContainsAny(path, new[] { "Adobe", "Acrobat", "AdobePDFShell", "CreativeCloud" });
        }

        private static bool TryGetKnownVendorShellExtensionRule(string publisher, string path, out int discount, out string rationale)
        {
            discount = 0;
            rationale = null;

            if (IsDropboxShellExtension(publisher, path))
            {
                discount = 8;
                rationale = "Bekannte signierte Dropbox-Shell-Erweiterung im Programmordner senkt die Heuristik.";
                return true;
            }

            if (IsBoxShellExtension(publisher, path))
            {
                discount = 8;
                rationale = "Bekannte signierte Box-Shell-Erweiterung im Programmordner senkt die Heuristik.";
                return true;
            }

            if (IsGoogleDriveShellExtension(publisher, path))
            {
                discount = 8;
                rationale = "Bekannte signierte Google-Drive-Shell-Erweiterung im Programmordner senkt die Heuristik.";
                return true;
            }

            if (IsTortoiseShellExtension(publisher, path))
            {
                discount = 8;
                rationale = "Bekannte signierte Tortoise-Shell-Erweiterung im Programmordner senkt die Heuristik.";
                return true;
            }

            if (IsAdobeShellExtension(publisher, path))
            {
                discount = 8;
                rationale = "Bekannte signierte Adobe-Shell-Erweiterung im Programmordner senkt die Heuristik.";
                return true;
            }

            return false;
        }

        private static bool IsOneDriveShellExtension(string publisher, string path)
        {
            if (!IsMicrosoftPublisher(publisher))
            {
                return false;
            }

            return ContainsAny(path, new[]
            {
                "\\Microsoft\\OneDrive\\",
                "\\OneDrive\\",
                "FileSyncShell",
                "OneDriveShell"
            });
        }

        private void ApplyExplorerComRiskNormalization(AutorunItem item)
        {
            if (item == null || !IsExplorerComMechanism(item.MechanismKey))
            {
                return;
            }

            var path = PathHelper.NormalizeExecutablePath(item.TargetCommand);
            if (string.IsNullOrWhiteSpace(path) || !PathHelper.SafeFileExists(path))
            {
                return;
            }

            if (!string.Equals(item.SignatureStatus, SignatureState.Valid.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var discount = 0;
            string rationale = null;

            if (IsOneDriveShellExtension(item.Publisher, path))
            {
                discount = PathHelper.IsPotentiallySystemBinary(path) ? 14 : 10;
                rationale = "Bekannte signierte OneDrive-Shell-Erweiterung senkt die Heuristik.";
            }
            else if (IsMicrosoftPublisher(item.Publisher) && PathHelper.IsUnderWindowsDirectory(path))
            {
                discount = 20;
                rationale = "Microsoft-signierte Explorer-/Shell-Erweiterung im Windows-Pfad senkt die Heuristik.";
            }
            else if (IsMicrosoftPublisher(item.Publisher) && PathHelper.IsPotentiallySystemBinary(path))
            {
                discount = 12;
                rationale = "Microsoft-signierte Explorer-/Shell-Erweiterung im Programmordner senkt die Heuristik.";
            }
            else if (PathHelper.IsPotentiallySystemBinary(path) && TryGetKnownVendorShellExtensionRule(item.Publisher, path, out discount, out rationale))
            {
                // discount and rationale assigned by explicit vendor rule.
            }

            if (discount <= 0)
            {
                return;
            }

            var previousRisk = item.RiskScore;
            item.RiskScore = Math.Max(0, item.RiskScore - discount);
            if (!string.IsNullOrWhiteSpace(rationale) && (string.IsNullOrWhiteSpace(item.Rationale) || item.Rationale.IndexOf(rationale, StringComparison.OrdinalIgnoreCase) < 0))
            {
                item.Rationale = string.IsNullOrWhiteSpace(item.Rationale) ? rationale : item.Rationale + " " + rationale;
            }

            logService.Info(string.Format(CultureInfo.InvariantCulture, "Explorer-COM-Whitelist angewandt: Mechanismus='{0}', Name='{1}', Risiko {2}->{3}, Regel='{4}', Pfad='{5}', Publisher='{6}'.", item.MechanismKey, item.Name, previousRisk, item.RiskScore, rationale ?? string.Empty, path, item.Publisher ?? string.Empty));
        }

        private static bool ShouldSkipRunOnceExValue(RegistryValueSnapshot value)
        {
            if (value == null)
            {
                return true;
            }

            if (string.Equals(value.ValueName, "Flags", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value.ValueName, "Title", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value.ValueName, "Description", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value.ValueName, "Version", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value.ValueName, "Locale", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return string.IsNullOrWhiteSpace(RegistryHelper.FormatValueData(value.ValueData));
        }

        private static bool LooksLikeClsid(string value)
        {
            Guid guid;
            return !string.IsNullOrWhiteSpace(value) && Guid.TryParse(value.Trim('{', '}'), out guid);
        }

        private static bool IsNetworkPath(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return value.TrimStart().StartsWith("\\\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool ContainsSuspiciousCommandTokens(string command)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                return false;
            }

            var text = command.ToLowerInvariant();
            return text.Contains("-enc")
                || text.Contains("-encodedcommand")
                || text.Contains("frombase64string")
                || text.Contains("downloadstring")
                || text.Contains("invoke-webrequest")
                || text.Contains("iwr ")
                || text.Contains("http://")
                || text.Contains("https://");
        }

        private static bool IsSuspiciousUserWritablePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var normalized = path.ToLowerInvariant();
            var temp = Path.GetTempPath().TrimEnd('\\').ToLowerInvariant();
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData).ToLowerInvariant();
            var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData).ToLowerInvariant();
            var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads").ToLowerInvariant();
            var publicProfile = Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments).ToLowerInvariant();
            return normalized.StartsWith(temp, StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(localAppData, StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(roamingAppData, StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(downloads, StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(publicProfile, StringComparison.OrdinalIgnoreCase)
                || normalized.IndexOf("\\temp\\", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasAlternateDataStreamSyntax(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            return path.IndexOf(':', 2) >= 0;
        }

        private static bool MimicsSystemBinaryOutsideWindowsPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var fileName = PathHelper.SafeGetFileName(path);
            return SystemLikeBinaryNames.Contains(fileName) && !PathHelper.IsUnderWindowsDirectory(path);
        }

        private static bool IsUserProfilePathInSystemContext(AutorunItem item, string path)
        {
            if (item == null || string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return (item.UserContext.IndexOf("System", StringComparison.OrdinalIgnoreCase) >= 0 || item.UserContext.IndexOf("Alle Benutzer", StringComparison.OrdinalIgnoreCase) >= 0)
                && path.StartsWith(userProfile, StringComparison.OrdinalIgnoreCase);
        }

        private static void BumpRiskAndRationale(AutorunItem item, int increment, string rationale)
        {
            item.RiskScore = Math.Max(0, Math.Min(100, item.RiskScore + increment));
            if (!string.IsNullOrWhiteSpace(rationale))
            {
                item.Rationale = string.IsNullOrWhiteSpace(item.Rationale) ? rationale : item.Rationale + " " + rationale;
            }
        }

        private bool TryResolveShortcut(string path, out string targetPath, out string arguments)
        {
            targetPath = string.Empty;
            arguments = string.Empty;

            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell", true);
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic shortcut = shell.CreateShortcut(path);
                targetPath = Convert.ToString(shortcut.TargetPath, CultureInfo.InvariantCulture);
                arguments = Convert.ToString(shortcut.Arguments, CultureInfo.InvariantCulture);
                return !string.IsNullOrWhiteSpace(targetPath);
            }
            catch (Exception ex)
            {
                logService.Warn("Shortcut-Auflösung fehlgeschlagen für " + path + ": " + ex.Message);
                return false;
            }
        }

        private string ResolveClsidServer(string clsid)
        {
            if (string.IsNullOrWhiteSpace(clsid))
            {
                return string.Empty;
            }

            foreach (var hive in new[] { RegistryHiveName.ClassesRoot, RegistryHiveName.LocalMachine })
            {
                foreach (var view in hive == RegistryHiveName.ClassesRoot ? new[] { RegistryViewKind.Default } : RegistryHelper.GetViewsToScan())
                {
                    foreach (var serverKey in new[] { "InprocServer32", "LocalServer32" })
                    {
                        var location = new RegistryLocation
                        {
                            Hive = hive,
                            View = view,
                            Path = hive == RegistryHiveName.ClassesRoot ? @"CLSID\" + clsid + @"\" + serverKey : @"Software\Classes\CLSID\" + clsid + @"\" + serverKey
                        };
                        var value = Convert.ToString(registryHelper.GetValue(location, string.Empty, string.Empty), CultureInfo.InvariantCulture);
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            return value;
                        }
                    }
                }
            }

            return clsid;
        }

        private static bool LooksLikeScriptHost(string command)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                return false;
            }

            var text = command.ToLowerInvariant();
            return text.Contains("powershell") || text.Contains("pwsh") || text.Contains("cmd.exe") || text.Contains("wscript") || text.Contains("cscript") || text.Contains("mshta") || text.Contains("rundll32") || text.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".vbs", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".js", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
        }
    }
}
