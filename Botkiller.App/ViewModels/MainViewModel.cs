using Botkiller.App.Models;
using Botkiller.App.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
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
        private readonly LocalizationService localizationService;

        private CancellationTokenSource cancellationTokenSource;
        private string title;
        private string statusMessage;
        private string statusMessageKey;
        private object[] statusMessageArguments;
        private int progressValue;
        private bool isProgressIndeterminate;
        private bool isBusy;
        private string lastBackupManifestPath;
        private ServiceTuningLevel selectedServiceLevel = ServiceTuningLevel.Medium;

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
            localizationService = LocalizationService.Instance;
            localizationService.LanguageChanged += LocalizationServiceOnLanguageChanged;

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

            ApplyLocalization();
            SetLocalizedStatus("status.ready");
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

        public bool IsProgressIndeterminate
        {
            get { return isProgressIndeterminate; }
            set { SetProperty(ref isProgressIndeterminate, value); }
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

        public string ResultCountText
        {
            get { return localizationService.Format("main.resultCount", ResultCount); }
        }

        public int SelectedResultCount
        {
            get { return Results.Count(item => item.IsSelected); }
        }

        public int LogLineCount
        {
            get { return LogLines.Count; }
        }

        public string LogLineCountText
        {
            get { return localizationService.Format("main.logCount", LogLineCount); }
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

                SetLocalizedStatus("status.scanCompleted", ResultCount, SelectedResultCount);
                ProgressValue = 100;
                logService.Info(string.Format("Scan abgeschlossen mit {0} Befunden.", ResultCount));
            }, "error.scanFailed").ConfigureAwait(true);
        }

        private async Task CreateBackupAsync()
        {
            await ExecuteBusyOperationAsync(async token =>
            {
                var selection = GetSelectedSafeItems();
                if (!selection.Autoruns.Any() && !selection.Services.Any())
                {
                    userPromptService.ShowWarning(localizationService["dialog.noSelection.title"], localizationService["dialog.backup.noSelection"]);
                    return;
                }

                var manifest = await Task.Run(() => backupManager.CaptureSnapshot(selection.Autoruns, selection.Services, false, CreateProgressHandler(), token), token).ConfigureAwait(true);
                LastBackupManifestPath = Path.Combine(manifest.BackupDirectory, "backup-manifest.json");
                SetLocalizedStatus("status.backupCreated", LastBackupManifestPath);
                logService.Info("Backup erstellt: " + LastBackupManifestPath);

                var backupMessage = localizationService.Format("dialog.backup.savedAt", LastBackupManifestPath);
                if (!string.IsNullOrWhiteSpace(manifest.RestorePointResult))
                {
                    backupMessage += "\n\n" + localizationService.TranslateValue(manifest.RestorePointResult);
                }

                if (IsRestorePointCreated(manifest.RestorePointResult))
                {
                    userPromptService.ShowInfo(localizationService["dialog.backup.createdTitle"], backupMessage);
                }
                else
                {
                    userPromptService.ShowWarning(localizationService["dialog.backup.createdWithoutRestorePointTitle"], backupMessage);
                }
            }, "error.backupFailed").ConfigureAwait(true);
        }

        private async Task ApplySelectionAsync()
        {
            var reviewItems = BuildChangeReviewItems();
            if (!reviewItems.Any())
            {
                userPromptService.ShowWarning(localizationService["dialog.noSelection.title"], localizationService["dialog.review.noSelection"]);
                return;
            }

            if (!userPromptService.ReviewPendingChanges(reviewItems))
            {
                return;
            }

            var plan = BuildReviewedApplyPlan(reviewItems);
            NotifySelectionChanged();

            if (!plan.HasChanges)
            {
                userPromptService.ShowWarning(localizationService["dialog.review.noChangesTitle"], localizationService["dialog.review.noChanges"]);
                return;
            }

            if (plan.HasForcedChanges)
            {
                if (!userPromptService.Confirm(localizationService["dialog.forceConfirm.title"], localizationService["dialog.forceConfirm.message"], MessageBoxImage.Warning))
                {
                    return;
                }
            }

            if (SelectedServiceLevel == ServiceTuningLevel.High && plan.Services.Any())
            {
                if (!userPromptService.Confirm(localizationService["dialog.highRisk.title"], localizationService["dialog.highRisk.message"], MessageBoxImage.Warning))
                {
                    return;
                }
            }

            ApplyCompletionNotification completionNotification = null;

            await ExecuteBusyOperationAsync(async token =>
            {
                var progress = CreateProgressHandler();
                var cleanupErrors = new List<string>();
                if (plan.HasForcedChanges)
                {
                    logService.Warn(string.Format("Erzwungene Änderungen freigegeben: {0} Autorun(s), {1} Dienst(e).", plan.ForcedAutoruns.Count, plan.ForcedServices.Count));
                }

                var manifest = await Task.Run(() => backupManager.CaptureSnapshot(plan.Autoruns, plan.Services, false, progress, token), token).ConfigureAwait(true);
                LastBackupManifestPath = Path.Combine(manifest.BackupDirectory, "backup-manifest.json");

                if (!IsRestorePointCreated(manifest.RestorePointResult))
                {
                    var warningMessage = localizationService.Format("dialog.backup.savedAt", LastBackupManifestPath) + "\n\n" + localizationService.TranslateValue(manifest.RestorePointResult) + "\n\n" + localizationService["dialog.restorePointMissing.continueQuestion"];
                    if (!userPromptService.Confirm(localizationService["dialog.restorePointMissing.title"], warningMessage, MessageBoxImage.Warning))
                    {
                        SetLocalizedStatus("status.restorePointMissingCanceled");
                        logService.Warn(StatusMessage + " " + manifest.RestorePointResult);
                        return;
                    }
                }

                await autorunRemover.ApplyAsync(plan.Autoruns, plan.ForcedAutoruns, manifest, progress, cleanupErrors, token).ConfigureAwait(true);
                await ApplyServiceChangesAsync(plan.Services, plan.ForcedServices, cleanupErrors, progress, token).ConfigureAwait(true);

                if (cleanupErrors.Any())
                {
                    SetLocalizedStatus("status.cleanupCompletedWithErrors", cleanupErrors.Count);
                    logService.Warn(StatusMessage);
                }
                else
                {
                    SetLocalizedStatus("status.applyCompleted");
                    logService.Info(StatusMessage);
                }

                completionNotification = new ApplyCompletionNotification(
                    cleanupErrors.Any(),
                    localizationService["cleanupSummary.windowTitle"],
                    localizationService["dialog.cleanup.completedTitle"],
                    BuildCleanupCompletionMessage(),
                    cleanupErrors.Select(localizationService.TranslateValue).ToList());
            }, "error.applyFailed").ConfigureAwait(true);

            if (completionNotification == null)
            {
                return;
            }

            if (completionNotification.HasErrors)
            {
                userPromptService.ShowCleanupSummary(completionNotification.SummaryTitle, completionNotification.MessageTitle, completionNotification.Message, completionNotification.Errors);
                return;
            }

            userPromptService.ShowInfo(completionNotification.MessageTitle, completionNotification.Message);
        }

        private async Task RestoreAsync()
        {
            var path = userPromptService.ShowOpenDialog(localizationService["dialog.restore.openTitle"], localizationService["dialog.restore.openFilter"]);
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (!userPromptService.Confirm(localizationService["dialog.restore.confirmTitle"], localizationService["dialog.restore.confirmMessage"], MessageBoxImage.Warning))
            {
                return;
            }

            await ExecuteBusyOperationAsync(async token =>
            {
                await Task.Run(() => backupManager.RestoreFromManifest(path, CreateProgressHandler(), token), token).ConfigureAwait(true);
                LastBackupManifestPath = path;
                SetLocalizedStatus("status.restoreCompleted");
                logService.Info("Wiederherstellung abgeschlossen aus " + path);
            }, "error.restoreFailed").ConfigureAwait(true);
        }

        private async Task ExportReportAsync()
        {
            var path = userPromptService.ShowSaveDialog(localizationService["dialog.export.title"], localizationService["dialog.export.filter"], localizationService["dialog.export.filePrefix"] + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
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

                SetLocalizedStatus("status.reportExported", path);
                logService.Info("Bericht exportiert: " + path);
            }, "error.exportFailed").ConfigureAwait(true);
        }

        private async Task ApplyServiceChangesAsync(IEnumerable<ServiceScanResult> services, ISet<ServiceScanResult> forcedServices, ICollection<string> cleanupErrors, IProgress<ScanProgressInfo> progress, CancellationToken token)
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

                    if (!service.SupportsSafeApply && !isForced)
                    {
                        service.Status = "Nur Bericht";
                        continue;
                    }

                    try
                    {
                        serviceControllerFacade.DisableService(service.ServiceName);
                        service.Status = isForced ? "Erzwungen deaktiviert" : "Deaktiviert";
                    }
                    catch (Exception ex)
                    {
                        var errorMessage = BuildCleanupErrorMessage(service, ex);
                        service.Status = "Fehler: " + ex.Message;
                        cleanupErrors?.Add(errorMessage);
                        logService.Warn(errorMessage);
                    }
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
            SetLocalizedStatus("status.cancelRequested");
        }

        private async Task ExecuteBusyOperationAsync(Func<CancellationToken, Task> operation, string errorTitleKey)
        {
            if (IsBusy)
            {
                return;
            }

            try
            {
                IsBusy = true;
                ProgressValue = 0;
                IsProgressIndeterminate = true;
                cancellationTokenSource = new CancellationTokenSource();
                await operation(cancellationTokenSource.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                SetLocalizedStatus("status.operationCanceled");
                logService.Warn(StatusMessage);
            }
            catch (Exception ex)
            {
                var errorTitle = localizationService[errorTitleKey];
                logService.Error(errorTitle, ex);
                StatusMessage = errorTitle + ": " + ex.Message;
                userPromptService.ShowError(errorTitle, ex.Message);
            }
            finally
            {
                cancellationTokenSource = null;
                IsProgressIndeterminate = false;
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

                IsProgressIndeterminate = false;
                ProgressValue = info.Percent;
                statusMessageKey = null;
                statusMessageArguments = null;
                var stage = localizationService.TranslateValue(info.Stage);
                var message = localizationService.TranslateValue(info.Message);
                StatusMessage = string.IsNullOrWhiteSpace(message) ? stage : stage + ": " + message;
            });
        }

        private void AddResult(ScanResultItemBase item)
        {
            if (item == null)
            {
                return;
            }

            item.IsSelected = true;
            item.ForceChangeStatus = ForcedChangePolicy.DescribeForceChangeStatus(item);
            item.PropertyChanged += ResultOnPropertyChanged;
            Results.Add(item);
            OnPropertyChanged(nameof(ResultCount));
            OnPropertyChanged(nameof(ResultCountText));
            OnPropertyChanged(nameof(SelectedResultCount));
            UpdateCommandStates();
        }

        private static bool IsRestorePointCreated(string restorePointResult)
        {
            return !string.IsNullOrWhiteSpace(restorePointResult)
                && (restorePointResult.StartsWith("Systemwiederherstellungspunkt erstellt", StringComparison.OrdinalIgnoreCase)
                    || restorePointResult.StartsWith("Systemwiederherstellungspunkt verfügbar", StringComparison.OrdinalIgnoreCase));
        }

        private string BuildCleanupCompletionMessage()
        {
            return localizationService["dialog.cleanup.completedMessage"];
        }

        private static string BuildCleanupErrorMessage(ScanResultItemBase item, Exception ex)
        {
            var localization = LocalizationService.Instance;
            var entryType = item is ServiceScanResult ? localization["cleanup.error.service"] : localization["cleanup.error.entry"];
            var itemName = item == null || string.IsNullOrWhiteSpace(item.Name)
                ? item == null ? localization["cleanup.error.unknownEntry"] : item.TargetCommand ?? item.SourcePath ?? localization["cleanup.error.unknownEntry"]
                : item.Name;
            var mechanism = item == null || string.IsNullOrWhiteSpace(item.Mechanism)
                ? string.Empty
                : " [" + item.Mechanism + "]";

            return localization.Format("cleanup.error.message", entryType, itemName, mechanism, ex.Message);
        }

        private void ResetResults()
        {
            foreach (var item in Results)
            {
                item.PropertyChanged -= ResultOnPropertyChanged;
            }

            Results.Clear();
            OnPropertyChanged(nameof(ResultCount));
            OnPropertyChanged(nameof(ResultCountText));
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

        private sealed class ApplyCompletionNotification
        {
            public ApplyCompletionNotification(bool hasErrors, string summaryTitle, string messageTitle, string message, IList<string> errors)
            {
                HasErrors = hasErrors;
                SummaryTitle = summaryTitle;
                MessageTitle = messageTitle;
                Message = message;
                Errors = errors ?? new List<string>();
            }

            public bool HasErrors { get; private set; }

            public string SummaryTitle { get; private set; }

            public string MessageTitle { get; private set; }

            public string Message { get; private set; }

            public IList<string> Errors { get; private set; }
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
            OnPropertyChanged(nameof(LogLineCountText));
        }

        private static IEnumerable<MechanismOption> CreateMechanisms()
        {
            return new[]
            {
                CreateMechanism("startupFolderCurrentUser"),
                CreateMechanism("startupFolderAllUsers"),
                CreateMechanism("registryRun"),
                CreateMechanism("registryRunOnce"),
                CreateMechanism("wow6432Run"),
                CreateMechanism("wow6432RunOnce"),
                CreateMechanism("policiesExplorerRun"),
                CreateMechanism("commandProcessorAutoRun"),
                CreateMechanism("runOnceEx"),
                CreateMechanism("terminalServerInstallRun"),
                CreateMechanism("terminalServerInstallRunOnce"),
                CreateMechanism("startupApproved"),
                CreateMechanism("scheduledTasks"),
                CreateMechanism("scheduledTasksLogon"),
                CreateMechanism("scheduledTasksBoot"),
                CreateMechanism("winlogonShell"),
                CreateMechanism("winlogonUserinit"),
                CreateMechanism("winlogonNotify"),
                CreateMechanism("appInitDlls"),
                CreateMechanism("appCertDlls"),
                CreateMechanism("ifeoDebugger"),
                CreateMechanism("silentProcessExit"),
                CreateMechanism("wmiPermanentEvents"),
                CreateMechanism("activeSetup"),
                CreateMechanism("bootExecute"),
                CreateMechanism("previewHandlers"),
                CreateMechanism("namespaceExtensions"),
                CreateMechanism("explorerVerbHandlers"),
                CreateMechanism("browserHelperObjects"),
                CreateMechanism("shellExtensionsApproved"),
                CreateMechanism("explorerBars"),
                CreateMechanism("contextMenuHandlers"),
                CreateMechanism("iconOverlayHandlers"),
                CreateMechanism("copyHookHandlers"),
                CreateMechanism("propertySheetHandlers"),
                CreateMechanism("dragDropHandlers"),
                CreateMechanism("columnHandlers"),
                CreateMechanism("shellExecuteHooks"),
                CreateMechanism("sharedTaskScheduler"),
                CreateMechanism("ssodl"),
                CreateMechanism("logonScripts"),
                CreateMechanism("gpScripts"),
                CreateMechanism("userinitMprLogonScript"),
                CreateMechanism("appxStartupTasks"),
                CreateMechanism("lsaAuthenticationPackages"),
                CreateMechanism("lsaSecuritySupportProviders"),
                CreateMechanism("lsaNotificationPackages"),
                CreateMechanism("printMonitors"),
                CreateMechanism("portMonitors"),
                CreateMechanism("networkProviders"),
                CreateMechanism("winsockProviders"),
                CreateMechanism("legacyRunServices"),
                CreateMechanism("legacyRunServicesOnce"),
                CreateMechanism("legacyWindowsLoadKeys")
            };
        }

        private static IEnumerable<CheckOption> CreateRootkitChecks()
        {
            return new[]
            {
                CreateRootkitCheck("drivers"),
                CreateRootkitCheck("signatures"),
                CreateRootkitCheck("peHeaders"),
                CreateRootkitCheck("minifilters"),
                CreateRootkitCheck("correlation"),
                CreateRootkitCheck("bootIndicators"),
                CreateRootkitCheck("eventLogs"),
                CreateRootkitCheck("wmiConsistency")
            };
        }

        private void LocalizationServiceOnLanguageChanged(object sender, EventArgs e)
        {
            ApplyLocalization();
            RefreshLocalizedResults();
            if (!string.IsNullOrWhiteSpace(statusMessageKey))
            {
                SetLocalizedStatus(statusMessageKey, statusMessageArguments);
            }
        }

        private void ApplyLocalization()
        {
            Title = localizationService["app.title"];

            foreach (var mechanism in AutorunMechanisms)
            {
                mechanism.DisplayName = localizationService[mechanism.DisplayNameKey];
                mechanism.Description = localizationService[mechanism.DescriptionKey];
            }

            foreach (var check in RootkitChecks)
            {
                check.DisplayName = localizationService[check.DisplayNameKey];
                check.Description = localizationService[check.DescriptionKey];
            }

            OnPropertyChanged(nameof(ResultCountText));
            OnPropertyChanged(nameof(LogLineCountText));
        }

        private void RefreshLocalizedResults()
        {
            foreach (var item in Results)
            {
                item.ForceChangeStatus = ForcedChangePolicy.DescribeForceChangeStatus(item);
                item.RefreshLocalization();
            }
        }

        private void SetLocalizedStatus(string key, params object[] arguments)
        {
            statusMessageKey = key;
            statusMessageArguments = arguments == null ? null : arguments.ToArray();
            StatusMessage = arguments == null || arguments.Length == 0
                ? localizationService[key]
                : string.Format(CultureInfo.CurrentCulture, localizationService[key], arguments);
        }

        private static MechanismOption CreateMechanism(string key)
        {
            return new MechanismOption
            {
                Key = key,
                DisplayNameKey = "mechanism." + key + ".name",
                DescriptionKey = "mechanism." + key + ".description",
                IsSelected = true
            };
        }

        private static CheckOption CreateRootkitCheck(string key)
        {
            return new CheckOption
            {
                Key = key,
                DisplayNameKey = "rootkit." + key + ".name",
                DescriptionKey = "rootkit." + key + ".description",
                IsSelected = true
            };
        }
    }
}