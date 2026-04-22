using Botkiller.App.Models;
using Botkiller.App.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace Botkiller.App.ViewModels
{
    public sealed class MainViewModel : ViewModelBase
    {
        private readonly AutorunScanner autorunScanner;
        private readonly AutorunRemover autorunRemover;
        private readonly BackupManager backupManager;
        private readonly ServiceControllerFacade serviceControllerFacade;
        private readonly ServiceClassifier serviceClassifier;
        private readonly RootkitScanner rootkitScanner;
        private readonly UserPromptService userPromptService;
        private readonly LogService logService;

        private CancellationTokenSource cancellationTokenSource;
        private string title = "Botkiller";
        private string statusMessage;
        private int progressValue;
        private bool isBusy;
        private bool dryRunMode = true;
        private string lastBackupManifestPath;
        private ServiceTuningLevel selectedServiceLevel = ServiceTuningLevel.Low;

        private readonly AsyncRelayCommand startScanCommand;
        private readonly AsyncRelayCommand applySelectionCommand;
        private readonly AsyncRelayCommand backupCommand;
        private readonly AsyncRelayCommand restoreCommand;
        private readonly AsyncRelayCommand exportReportCommand;
        private readonly RelayCommand selectAllCommand;
        private readonly RelayCommand selectNoneCommand;
        private readonly RelayCommand cancelCommand;
        private readonly RelayCommand showLogCommand;

        public MainViewModel(
            AutorunScanner autorunScanner,
            AutorunRemover autorunRemover,
            BackupManager backupManager,
            ServiceControllerFacade serviceControllerFacade,
            ServiceClassifier serviceClassifier,
            RootkitScanner rootkitScanner,
            UserPromptService userPromptService,
            LogService logService)
        {
            this.autorunScanner = autorunScanner;
            this.autorunRemover = autorunRemover;
            this.backupManager = backupManager;
            this.serviceControllerFacade = serviceControllerFacade;
            this.serviceClassifier = serviceClassifier;
            this.rootkitScanner = rootkitScanner;
            this.userPromptService = userPromptService;
            this.logService = logService;

            AutorunMechanisms = new ObservableCollection<MechanismOption>(CreateMechanisms());
            RootkitChecks = new ObservableCollection<CheckOption>(CreateRootkitChecks());
            Results = new ObservableCollection<ScanResultItemBase>();
            LogLines = new ObservableCollection<string>(logService.GetRecentLines(160));
            logService.LineWritten += LogServiceOnLineWritten;

            startScanCommand = new AsyncRelayCommand(StartScanAsync, () => !IsBusy);
            applySelectionCommand = new AsyncRelayCommand(ApplySelectionAsync, () => !IsBusy && HasSelectedChangeReviewItems());
            backupCommand = new AsyncRelayCommand(CreateBackupAsync, () => !IsBusy && Results.Any(item => item.IsSelected && item.SupportsSafeApply));
            restoreCommand = new AsyncRelayCommand(RestoreAsync, () => !IsBusy);
            exportReportCommand = new AsyncRelayCommand(ExportReportAsync, () => !IsBusy && Results.Count > 0);
            selectAllCommand = new RelayCommand(_ => SelectAllResults(), _ => !IsBusy && Results.Count > 0);
            selectNoneCommand = new RelayCommand(_ => SelectNoResults(), _ => !IsBusy && Results.Count > 0);
            cancelCommand = new RelayCommand(_ => CancelCurrentOperation(), _ => IsBusy);
            showLogCommand = new RelayCommand(_ => userPromptService.OpenWithShell(logService.CurrentLogFilePath), _ => File.Exists(logService.CurrentLogFilePath));

            statusMessage = "Bereit. Standardmodus ist Dry-Run mit Vorschau und Backup.";
        }

        public string Title
        {
            get { return title; }
            set { SetProperty(ref title, value); }
        }

        public ObservableCollection<MechanismOption> AutorunMechanisms { get; }

        public ObservableCollection<CheckOption> RootkitChecks { get; }

        public ObservableCollection<ScanResultItemBase> Results { get; }

        public ObservableCollection<string> LogLines { get; }

        public string StatusMessage
        {
            get { return statusMessage; }
            set { SetProperty(ref statusMessage, value); }
        }

        public int ProgressValue
        {
            get { return progressValue; }
            set { SetProperty(ref progressValue, value); }
        }

        public bool IsBusy
        {
            get { return isBusy; }
            set
            {
                if (SetProperty(ref isBusy, value))
                {
                    UpdateCommandStates();
                }
            }
        }

        public bool DryRunMode
        {
            get { return dryRunMode; }
            set { SetProperty(ref dryRunMode, value); }
        }

        public string LastBackupManifestPath
        {
            get { return lastBackupManifestPath; }
            set { SetProperty(ref lastBackupManifestPath, value); }
        }

        public ServiceTuningLevel SelectedServiceLevel
        {
            get { return selectedServiceLevel; }
            set
            {
                if (SetProperty(ref selectedServiceLevel, value))
                {
                    OnPropertyChanged(nameof(ServiceLevelOff));
                    OnPropertyChanged(nameof(ServiceLevelLow));
                    OnPropertyChanged(nameof(ServiceLevelMedium));
                    OnPropertyChanged(nameof(ServiceLevelHigh));
                }
            }
        }

        public bool ServiceLevelOff
        {
            get { return SelectedServiceLevel == ServiceTuningLevel.Off; }
            set { if (value) { SelectedServiceLevel = ServiceTuningLevel.Off; } }
        }

        public bool ServiceLevelLow
        {
            get { return SelectedServiceLevel == ServiceTuningLevel.Low; }
            set { if (value) { SelectedServiceLevel = ServiceTuningLevel.Low; } }
        }

        public bool ServiceLevelMedium
        {
            get { return SelectedServiceLevel == ServiceTuningLevel.Medium; }
            set { if (value) { SelectedServiceLevel = ServiceTuningLevel.Medium; } }
        }

        public bool ServiceLevelHigh
        {
            get { return SelectedServiceLevel == ServiceTuningLevel.High; }
            set { if (value) { SelectedServiceLevel = ServiceTuningLevel.High; } }
        }

        public int ResultCount
        {
            get { return Results.Count; }
        }

        public int SelectedResultCount
        {
            get { return Results.Count(item => item.IsSelected); }
        }

        public int LogLineCount
        {
            get { return LogLines.Count; }
        }

        public ICommand StartScanCommand
        {
            get { return startScanCommand; }
        }

        public ICommand ApplySelectionCommand
        {
            get { return applySelectionCommand; }
        }

        public ICommand SelectAllCommand
        {
            get { return selectAllCommand; }
        }

        public ICommand SelectNoneCommand
        {
            get { return selectNoneCommand; }
        }

        public ICommand BackupCommand
        {
            get { return backupCommand; }
        }

        public ICommand RestoreCommand
        {
            get { return restoreCommand; }
        }

        public ICommand ExportReportCommand
        {
            get { return exportReportCommand; }
        }

        public ICommand ShowLogCommand
        {
            get { return showLogCommand; }
        }

        public ICommand CancelCommand
        {
            get { return cancelCommand; }
        }

        private async Task StartScanAsync()
        {
            await ExecuteBusyOperationAsync(async token =>
            {
                logService.Info("Scan gestartet.");
                ResetResults();
                var progress = CreateProgressHandler();

                var autorunResults = await autorunScanner.ScanAsync(AutorunMechanisms.Where(item => item.IsSelected).Select(item => item.Key), token, progress).ConfigureAwait(true);
                var serviceResults = await Task.Run(() => serviceClassifier.BuildResults(serviceControllerFacade.EnumerateServices(true), SelectedServiceLevel), token).ConfigureAwait(true);
                IList<RootkitFinding> rootkitResults = new List<RootkitFinding>();
                if (RootkitChecks.Any(item => item.IsSelected))
                {
                    rootkitResults = await rootkitScanner.ScanAsync(RootkitChecks.Where(item => item.IsSelected).Select(item => item.Key), token, progress).ConfigureAwait(true);
                }

                foreach (var item in autorunResults.Cast<ScanResultItemBase>().Concat(serviceResults).Concat(rootkitResults))
                {
                    AddResult(item);
                }

                StatusMessage = string.Format("Scan abgeschlossen. {0} Befunde, davon {1} ausgewählt.", ResultCount, SelectedResultCount);
                ProgressValue = 100;
                logService.Info(string.Format("Scan abgeschlossen mit {0} Befunden.", ResultCount));
            }, "Scan fehlgeschlagen").ConfigureAwait(true);
        }

        private async Task CreateBackupAsync()
        {
            await ExecuteBusyOperationAsync(async token =>
            {
                var selection = GetSelectedSafeItems();
                if (!selection.Autoruns.Any() && !selection.Services.Any())
                {
                    userPromptService.ShowWarning("Keine Auswahl", "Für das Backup sind keine sicher anwendbaren Befunde ausgewählt.");
                    return;
                }

                var manifest = await Task.Run(() => backupManager.CaptureSnapshot(selection.Autoruns, selection.Services, DryRunMode, CreateProgressHandler(), token), token).ConfigureAwait(true);
                LastBackupManifestPath = Path.Combine(manifest.BackupDirectory, "backup-manifest.json");
                StatusMessage = "Backup erstellt: " + LastBackupManifestPath;
                logService.Info("Backup erstellt: " + LastBackupManifestPath);
                userPromptService.ShowInfo("Backup erstellt", "Backup-Manifest gespeichert unter:\n" + LastBackupManifestPath);
            }, "Backup fehlgeschlagen").ConfigureAwait(true);
        }

        private async Task ApplySelectionAsync()
        {
            var reviewItems = BuildChangeReviewItems();
            if (!reviewItems.Any())
            {
                userPromptService.ShowWarning("Keine Auswahl", "Es sind keine Autorun- oder Dienstbefunde für den Änderungsdialog ausgewählt.");
                return;
            }

            if (!userPromptService.ReviewPendingChanges(reviewItems, DryRunMode))
            {
                return;
            }

            var plan = BuildReviewedApplyPlan(reviewItems);
            NotifySelectionChanged();

            if (!plan.HasChanges)
            {
                userPromptService.ShowWarning("Keine freigegebenen Änderungen", "Es wurden keine automatisch anwendbaren oder explizit erzwungenen Änderungen freigegeben. Notify-only Befunde benötigen den Force-Haken; geschützte Windows-Komponenten bleiben blockiert.");
                return;
            }

            if (plan.HasForcedChanges && !DryRunMode)
            {
                if (!userPromptService.Confirm("Erzwungene Änderung bestätigen", "Erzwungene Änderungen an notify-only Elementen können Windows beschädigen, unbootbar machen oder die Installation zerstören. Auch mit Backup erfolgt das auf eigenes Risiko. Wirklich fortfahren?", MessageBoxImage.Warning))
                {
                    return;
                }
            }

            if (SelectedServiceLevel == ServiceTuningLevel.High && plan.Services.Any())
            {
                if (!userPromptService.Confirm("High-Risk-Bestätigung", "High kann viele optionale Dienste deaktivieren. Es wird weiterhin eine harte Schutzliste genutzt, aber Fehlklassifikationen sind möglich. Wirklich fortfahren?", MessageBoxImage.Warning))
                {
                    return;
                }
            }

            await ExecuteBusyOperationAsync(async token =>
            {
                var progress = CreateProgressHandler();
                if (plan.HasForcedChanges)
                {
                    logService.Warn(string.Format("Erzwungene Änderungen freigegeben: {0} Autorun(s), {1} Dienst(e).", plan.ForcedAutoruns.Count, plan.ForcedServices.Count));
                }

                var manifest = await Task.Run(() => backupManager.CaptureSnapshot(plan.Autoruns, plan.Services, DryRunMode, progress, token), token).ConfigureAwait(true);
                LastBackupManifestPath = Path.Combine(manifest.BackupDirectory, "backup-manifest.json");
                await autorunRemover.ApplyAsync(plan.Autoruns, plan.ForcedAutoruns, manifest, DryRunMode, progress, token).ConfigureAwait(true);
                await ApplyServiceChangesAsync(plan.Services, plan.ForcedServices, progress, token).ConfigureAwait(true);

                StatusMessage = DryRunMode ? "Dry-Run abgeschlossen. Keine Änderungen geschrieben." : "Änderungen angewendet. Wiederherstellung über das Backup-Manifest möglich.";
                logService.Info(StatusMessage);
            }, "Änderungen konnten nicht angewendet werden").ConfigureAwait(true);
        }

        private async Task RestoreAsync()
        {
            var path = userPromptService.ShowOpenDialog("Backup-Manifest auswählen", "Botkiller Backup (*.json)|*.json|Alle Dateien (*.*)|*.*");
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (!userPromptService.Confirm("Wiederherstellen", "Die im Manifest beschriebenen Zustände werden wiederhergestellt. Fortfahren?", MessageBoxImage.Warning))
            {
                return;
            }

            await ExecuteBusyOperationAsync(async token =>
            {
                await Task.Run(() => backupManager.RestoreFromManifest(path, CreateProgressHandler(), token), token).ConfigureAwait(true);
                LastBackupManifestPath = path;
                StatusMessage = "Wiederherstellung abgeschlossen.";
                logService.Info("Wiederherstellung abgeschlossen aus " + path);
            }, "Wiederherstellung fehlgeschlagen").ConfigureAwait(true);
        }

        private async Task ExportReportAsync()
        {
            var path = userPromptService.ShowSaveDialog("Bericht exportieren", "JSON (*.json)|*.json", "Botkiller-Report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            await ExecuteBusyOperationAsync(async _ =>
            {
                await Task.Run(() =>
                {
                    using (var stream = File.Create(path))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(List<ScanResultItemBase>));
                        serializer.WriteObject(stream, Results.ToList());
                    }
                }).ConfigureAwait(true);

                StatusMessage = "Bericht exportiert: " + path;
                logService.Info("Bericht exportiert: " + path);
            }, "Berichtsexport fehlgeschlagen").ConfigureAwait(true);
        }

        private async Task ApplyServiceChangesAsync(IEnumerable<ServiceScanResult> services, ISet<ServiceScanResult> forcedServices, IProgress<ScanProgressInfo> progress, CancellationToken token)
        {
            var selectedServices = services == null ? new List<ServiceScanResult>() : services.ToList();
            var forceSet = forcedServices ?? new HashSet<ServiceScanResult>();
            var total = selectedServices.Count;
            var processed = 0;

            await Task.Run(() =>
            {
                foreach (var service in selectedServices)
                {
                    token.ThrowIfCancellationRequested();
                    processed++;
                    progress?.Report(new ScanProgressInfo
                    {
                        Stage = "Apply",
                        Message = "Deaktiviere Dienst " + service.ServiceName,
                        Percent = total == 0 ? 0 : (int)Math.Min(100, Math.Round((double)processed * 100.0 / total, MidpointRounding.AwayFromZero))
                    });

                    var isForced = forceSet.Contains(service);

                    if (DryRunMode)
                    {
                        service.Status = isForced ? "Dry-Run (Force)" : "Dry-Run";
                        continue;
                    }

                    if (!service.SupportsSafeApply && !isForced)
                    {
                        service.Status = "Nur Bericht";
                        continue;
                    }

                    serviceControllerFacade.DisableService(service.ServiceName);
                    service.Status = isForced ? "Erzwungen deaktiviert" : "Deaktiviert";
                }
            }, token).ConfigureAwait(true);
        }

        private void SelectAllResults()
        {
            foreach (var item in Results)
            {
                item.IsSelected = true;
            }

            NotifySelectionChanged();
        }

        private void SelectNoResults()
        {
            foreach (var item in Results)
            {
                item.IsSelected = false;
            }

            NotifySelectionChanged();
        }

        private void CancelCurrentOperation()
        {
            cancellationTokenSource?.Cancel();
            StatusMessage = "Abbruch angefordert...";
        }

        private async Task ExecuteBusyOperationAsync(Func<CancellationToken, Task> operation, string errorTitle)
        {
            if (IsBusy)
            {
                return;
            }

            try
            {
                IsBusy = true;
                ProgressValue = 0;
                cancellationTokenSource = new CancellationTokenSource();
                await operation(cancellationTokenSource.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                StatusMessage = "Vorgang abgebrochen.";
                logService.Warn(StatusMessage);
            }
            catch (Exception ex)
            {
                logService.Error(errorTitle, ex);
                StatusMessage = errorTitle + ": " + ex.Message;
                userPromptService.ShowError(errorTitle, ex.Message);
            }
            finally
            {
                cancellationTokenSource = null;
                IsBusy = false;
                UpdateCommandStates();
            }
        }

        private IProgress<ScanProgressInfo> CreateProgressHandler()
        {
            return new Progress<ScanProgressInfo>(info =>
            {
                if (info == null)
                {
                    return;
                }

                ProgressValue = info.Percent;
                StatusMessage = string.IsNullOrWhiteSpace(info.Message) ? info.Stage : info.Stage + ": " + info.Message;
            });
        }

        private void AddResult(ScanResultItemBase item)
        {
            if (item == null)
            {
                return;
            }

            item.ForceChangeStatus = ForcedChangePolicy.DescribeForceChangeStatus(item);
            item.PropertyChanged += ResultOnPropertyChanged;
            Results.Add(item);
            OnPropertyChanged(nameof(ResultCount));
            OnPropertyChanged(nameof(SelectedResultCount));
            UpdateCommandStates();
        }

        private void ResetResults()
        {
            foreach (var item in Results)
            {
                item.PropertyChanged -= ResultOnPropertyChanged;
            }

            Results.Clear();
            OnPropertyChanged(nameof(ResultCount));
            OnPropertyChanged(nameof(SelectedResultCount));
            UpdateCommandStates();
        }

        private void ResultOnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ScanResultItemBase.IsSelected))
            {
                NotifySelectionChanged();
            }
        }

        private void NotifySelectionChanged()
        {
            OnPropertyChanged(nameof(SelectedResultCount));
            UpdateCommandStates();
        }

        private bool HasSelectedChangeReviewItems()
        {
            return Results.Any(item => item.IsSelected && ForcedChangePolicy.IsChangeReviewCandidate(item));
        }

        private List<ChangeReviewItem> BuildChangeReviewItems()
        {
            return Results
                .Where(item => item.IsSelected && ForcedChangePolicy.IsChangeReviewCandidate(item))
                .Select(item => new ChangeReviewItem(item, ForcedChangePolicy.Evaluate(item)))
                .OrderByDescending(item => item.RiskScore)
                .ThenBy(item => item.Mechanism, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private ReviewedApplyPlan BuildReviewedApplyPlan(IEnumerable<ChangeReviewItem> reviewItems)
        {
            var plan = new ReviewedApplyPlan();

            foreach (var reviewItem in reviewItems ?? Enumerable.Empty<ChangeReviewItem>())
            {
                if (reviewItem == null || reviewItem.SourceItem == null)
                {
                    continue;
                }

                var effectiveApply = reviewItem.ApplyChange && (reviewItem.SourceItem.SupportsSafeApply || reviewItem.ForceChangeRequested);
                reviewItem.SourceItem.IsSelected = effectiveApply;
                if (!effectiveApply)
                {
                    continue;
                }

                var autorun = reviewItem.SourceItem as AutorunItem;
                if (autorun != null)
                {
                    plan.Autoruns.Add(autorun);
                    if (reviewItem.ForceChangeRequested)
                    {
                        plan.ForcedAutoruns.Add(autorun);
                    }

                    continue;
                }

                var service = reviewItem.SourceItem as ServiceScanResult;
                if (service != null)
                {
                    plan.Services.Add(service);
                    if (reviewItem.ForceChangeRequested)
                    {
                        plan.ForcedServices.Add(service);
                    }
                }
            }

            return plan;
        }

        private (List<AutorunItem> Autoruns, List<ServiceScanResult> Services) GetSelectedSafeItems()
        {
            return (
                Results.OfType<AutorunItem>().Where(item => item.IsSelected && item.SupportsSafeApply).ToList(),
                Results.OfType<ServiceScanResult>().Where(item => item.IsSelected && item.SupportsSafeApply).ToList());
        }

        private sealed class ReviewedApplyPlan
        {
            public ReviewedApplyPlan()
            {
                Autoruns = new List<AutorunItem>();
                ForcedAutoruns = new HashSet<AutorunItem>();
                Services = new List<ServiceScanResult>();
                ForcedServices = new HashSet<ServiceScanResult>();
            }

            public List<AutorunItem> Autoruns { get; private set; }

            public HashSet<AutorunItem> ForcedAutoruns { get; private set; }

            public List<ServiceScanResult> Services { get; private set; }

            public HashSet<ServiceScanResult> ForcedServices { get; private set; }

            public bool HasChanges
            {
                get { return Autoruns.Any() || Services.Any(); }
            }

            public bool HasForcedChanges
            {
                get { return ForcedAutoruns.Any() || ForcedServices.Any(); }
            }
        }

        private void UpdateCommandStates()
        {
            startScanCommand.RaiseCanExecuteChanged();
            applySelectionCommand.RaiseCanExecuteChanged();
            backupCommand.RaiseCanExecuteChanged();
            restoreCommand.RaiseCanExecuteChanged();
            exportReportCommand.RaiseCanExecuteChanged();
            selectAllCommand.RaiseCanExecuteChanged();
            selectNoneCommand.RaiseCanExecuteChanged();
            cancelCommand.RaiseCanExecuteChanged();
            showLogCommand.RaiseCanExecuteChanged();
        }

        private void LogServiceOnLineWritten(object sender, LogLineAppendedEventArgs e)
        {
            if (e == null || string.IsNullOrWhiteSpace(e.Line))
            {
                return;
            }

            var dispatcher = Application.Current == null ? null : Application.Current.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(() => AppendLogLine(e.Line)));
                return;
            }

            AppendLogLine(e.Line);
        }

        private void AppendLogLine(string line)
        {
            LogLines.Add(line);
            while (LogLines.Count > 220)
            {
                LogLines.RemoveAt(0);
            }

            OnPropertyChanged(nameof(LogLineCount));
        }

        private static IEnumerable<MechanismOption> CreateMechanisms()
        {
            return new[]
            {
                new MechanismOption { Key = "startupFolderCurrentUser", DisplayName = "Startup-Ordner aktueller Benutzer", Description = "Dateien und Verknüpfungen im benutzerspezifischen Startup-Ordner.", IsSelected = true },
                new MechanismOption { Key = "startupFolderAllUsers", DisplayName = "Startup-Ordner alle Benutzer", Description = "Dateien und Verknüpfungen im gemeinsamen Startup-Ordner.", IsSelected = true },
                new MechanismOption { Key = "registryRun", DisplayName = "Registry Run", Description = "64-Bit bzw. Standard-Run-Keys in HKCU/HKLM.", IsSelected = true },
                new MechanismOption { Key = "registryRunOnce", DisplayName = "Registry RunOnce", Description = "64-Bit bzw. Standard-RunOnce-Keys in HKCU/HKLM.", IsSelected = true },
                new MechanismOption { Key = "wow6432Run", DisplayName = "WOW6432 Run", Description = "32-Bit-Run-Keys in HKCU/HKLM.", IsSelected = true },
                new MechanismOption { Key = "wow6432RunOnce", DisplayName = "WOW6432 RunOnce", Description = "32-Bit-RunOnce-Keys in HKCU/HKLM.", IsSelected = true },
                new MechanismOption { Key = "policiesExplorerRun", DisplayName = "Policies Explorer Run", Description = "Run-Policies unter Explorer.", IsSelected = true },
                new MechanismOption { Key = "commandProcessorAutoRun", DisplayName = "Command Processor AutoRun", Description = "AutoRun-Hooks für cmd.exe in Benutzer- und Systemkontexten.", IsSelected = true },
                new MechanismOption { Key = "runOnceEx", DisplayName = "RunOnceEx", Description = "Verschachtelte RunOnceEx-Unterzweige inklusive zusätzlicher Benutzerhives.", IsSelected = true },
                new MechanismOption { Key = "terminalServerInstallRun", DisplayName = "Terminal Server Install Run", Description = "Install-Mode-Run-Werte für Terminal-Server-/RDS-Kontexte.", IsSelected = true },
                new MechanismOption { Key = "terminalServerInstallRunOnce", DisplayName = "Terminal Server Install RunOnce", Description = "Install-Mode-RunOnce-Werte für Terminal-Server-/RDS-Kontexte.", IsSelected = true },
                new MechanismOption { Key = "startupApproved", DisplayName = "StartupApproved", Description = "Explorer-Statuswerte für Startup-Elemente.", IsSelected = true },
                new MechanismOption { Key = "scheduledTasks", DisplayName = "Geplante Aufgaben", Description = "Alle geplanten Aufgaben inklusive versteckter Tasks.", IsSelected = true },
                new MechanismOption { Key = "scheduledTasksLogon", DisplayName = "Tasks mit Logon-Trigger", Description = "Geplante Aufgaben, die bei Anmeldung laufen.", IsSelected = true },
                new MechanismOption { Key = "scheduledTasksBoot", DisplayName = "Tasks mit Boot-/Startup-Trigger", Description = "Geplante Aufgaben mit Boot- oder Startup-Trigger.", IsSelected = true },
                new MechanismOption { Key = "winlogonShell", DisplayName = "Winlogon Shell", Description = "Abweichungen vom erwarteten Shell-Wert.", IsSelected = true },
                new MechanismOption { Key = "winlogonUserinit", DisplayName = "Winlogon Userinit", Description = "Abweichungen vom erwarteten Userinit-Wert.", IsSelected = true },
                new MechanismOption { Key = "winlogonNotify", DisplayName = "Winlogon Notify", Description = "Winlogon-Notify-Unterzweige.", IsSelected = true },
                new MechanismOption { Key = "appInitDlls", DisplayName = "AppInit DLLs", Description = "Globale DLL-Injektion über AppInit_DLLs.", IsSelected = true },
                new MechanismOption { Key = "appCertDlls", DisplayName = "AppCert DLLs", Description = "Session-Manager AppCertDlls für Prozessstart-Hooks, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "ifeoDebugger", DisplayName = "IFEO Debugger", Description = "Debugger-Hijacks unter Image File Execution Options.", IsSelected = true },
                new MechanismOption { Key = "silentProcessExit", DisplayName = "SilentProcessExit", Description = "MonitorProcess-Einträge unter SilentProcessExit.", IsSelected = true },
                new MechanismOption { Key = "wmiPermanentEvents", DisplayName = "WMI Permanent Events", Description = "Permanente WMI-Event-Subscriptions und Consumer.", IsSelected = true },
                new MechanismOption { Key = "activeSetup", DisplayName = "Active Setup", Description = "StubPath-basierte Einträge für neue Benutzer.", IsSelected = true },
                new MechanismOption { Key = "bootExecute", DisplayName = "BootExecute", Description = "Session-Manager-BootExecute-Einträge.", IsSelected = true },
                new MechanismOption { Key = "previewHandlers", DisplayName = "Preview Handlers", Description = "COM-basierte Vorschau-Handler aus der PreviewHandlers-Registrierung, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "namespaceExtensions", DisplayName = "Namespace Extensions", Description = "Explorer-NameSpace-Erweiterungen für Desktop, Dieser PC und Systembereiche, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "explorerVerbHandlers", DisplayName = "Explorer Verb Handlers", Description = "COM-basierte DelegateExecute-/ExplorerCommandHandler-Werte unter Shell-Verben inklusive CommandStore und ExtendedSubCommandsKey, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "browserHelperObjects", DisplayName = "Browser Helper Objects", Description = "IE/Explorer-Browser-Helper-Objects als COM-Unterzweige, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "shellExtensionsApproved", DisplayName = "Shell Extensions Approved", Description = "Freigegebene Shell-Erweiterungen aus dem Approved-Zweig, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "explorerBars", DisplayName = "Explorer Bars", Description = "COM-basierte Explorer Bars / Band Objects, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "contextMenuHandlers", DisplayName = "Context Menu Handlers", Description = "Explorer-Kontextmenü-Handler aus Klassenregistrierungen, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "iconOverlayHandlers", DisplayName = "Icon Overlay Handlers", Description = "Explorer-ShellIconOverlayIdentifiers als COM-Handler, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "copyHookHandlers", DisplayName = "Copy Hook Handlers", Description = "Explorer-CopyHook-Handler für Kopier- und Verschiebevorgänge, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "propertySheetHandlers", DisplayName = "Property Sheet Handlers", Description = "Explorer-Eigenschaftsblatt-Handler aus Klassenregistrierungen, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "dragDropHandlers", DisplayName = "DragDrop Handlers", Description = "Explorer-DragDrop-Handler aus Klassenregistrierungen, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "columnHandlers", DisplayName = "Column Handlers", Description = "Explorer-Spalten-Handler aus Klassenregistrierungen, nur Bericht.", IsSelected = true },
                new MechanismOption { Key = "shellExecuteHooks", DisplayName = "ShellExecuteHooks", Description = "Explorer-ShellExecuteHooks.", IsSelected = true },
                new MechanismOption { Key = "sharedTaskScheduler", DisplayName = "SharedTaskScheduler", Description = "SharedTaskScheduler-CLSID-Hooks.", IsSelected = true },
                new MechanismOption { Key = "ssodl", DisplayName = "Shell Service Object Delay Load", Description = "SSODL-Registrierungen.", IsSelected = true },
                new MechanismOption { Key = "logonScripts", DisplayName = "Logon-Skripte", Description = "Gruppenrichtlinien-Logon-Skripte.", IsSelected = true },
                new MechanismOption { Key = "gpScripts", DisplayName = "Startup-/GP-Skripte", Description = "Gruppenrichtlinien-Startup-Skripte.", IsSelected = true },
                new MechanismOption { Key = "userinitMprLogonScript", DisplayName = "UserInitMprLogonScript", Description = "Benutzerdefinierte MPR-Logon-Skripte.", IsSelected = true },
                new MechanismOption { Key = "appxStartupTasks", DisplayName = "AppX/UWP Startup Tasks", Description = "StartupTask-Status für AppX/MSIX-Aufgaben.", IsSelected = true },
                new MechanismOption { Key = "lsaAuthenticationPackages", DisplayName = "LSA Authentication Packages", Description = "LSA-Authentifizierungspakete.", IsSelected = true },
                new MechanismOption { Key = "lsaSecuritySupportProviders", DisplayName = "Security Support Providers", Description = "LSA Security Packages und OSConfig-Pakete.", IsSelected = true },
                new MechanismOption { Key = "lsaNotificationPackages", DisplayName = "Notification Packages", Description = "LSA Notification Packages.", IsSelected = true },
                new MechanismOption { Key = "printMonitors", DisplayName = "Print Monitors", Description = "Druckmonitor-Registrierungen.", IsSelected = true },
                new MechanismOption { Key = "portMonitors", DisplayName = "Port Monitors", Description = "Portmonitor-Registrierungen im Print-Branch.", IsSelected = true },
                new MechanismOption { Key = "networkProviders", DisplayName = "Network Providers", Description = "Netzwerk-Provider-Reihenfolge und ProviderPath.", IsSelected = true },
                new MechanismOption { Key = "winsockProviders", DisplayName = "Winsock Provider", Description = "Winsock-Kataloge und Namespace-Provider.", IsSelected = true },
                new MechanismOption { Key = "legacyRunServices", DisplayName = "Legacy RunServices", Description = "Alte RunServices-Schlüssel.", IsSelected = true },
                new MechanismOption { Key = "legacyRunServicesOnce", DisplayName = "Legacy RunServicesOnce", Description = "Alte RunServicesOnce-Schlüssel.", IsSelected = true },
                new MechanismOption { Key = "legacyWindowsLoadKeys", DisplayName = "Legacy Windows Load Keys", Description = "Historische Windows\\Load- und Run-Werte.", IsSelected = true }
            };
        }

        private static IEnumerable<CheckOption> CreateRootkitChecks()
        {
            return new[]
            {
                new CheckOption { Key = "drivers", DisplayName = "Geladene Treiber und Treiberdienste", Description = "Korrelation zwischen Registry, SCM, WMI und geladenen Modulen.", IsSelected = true },
                new CheckOption { Key = "signatures", DisplayName = "Signaturprüfung", Description = "WinVerifyTrust-basierte Signaturprüfung für Treiberdateien.", IsSelected = true },
                new CheckOption { Key = "peHeaders", DisplayName = "PE-Header und Abschnittsanomalien", Description = "PE-Struktur und auffällige Abschnittsflags.", IsSelected = true },
                new CheckOption { Key = "minifilters", DisplayName = "Minifilter- und Filterkonfiguration", Description = "Minifilter-Instanzen und Altitudes.", IsSelected = true },
                new CheckOption { Key = "correlation", DisplayName = "Quervergleich mit Tasks und Services", Description = "Verwaiste Task-Dateien und Korrelationen.", IsSelected = true },
                new CheckOption { Key = "bootIndicators", DisplayName = "Boot- und Code-Integrity-Indikatoren", Description = "SystemStartOptions und CI-Konfigurationen lesend prüfen.", IsSelected = true },
                new CheckOption { Key = "eventLogs", DisplayName = "Relevante Event Logs", Description = "Code Integrity, System und Defender-Ereignisse lesen.", IsSelected = true },
                new CheckOption { Key = "wmiConsistency", DisplayName = "WMI-Konsistenz", Description = "Orphan-Bindings und permanente WMI-Objekte plausibilisieren.", IsSelected = true }
            };
        }
    }
}