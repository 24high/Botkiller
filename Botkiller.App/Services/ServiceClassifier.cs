using Botkiller.App.Helpers;
using Botkiller.App.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Botkiller.App.Services
{
    public sealed class ServiceClassifier
    {
        private static readonly HashSet<string> CriticalAllowList = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RpcSs",
            "RpcEptMapper",
            "DcomLaunch",
            "EventSystem",
            "COMSysApp",
            "SENS",
            "PlugPlay",
            "DeviceInstall",
            "DeviceAssociationService",
            "DsmSvc",
            "EventLog",
            "ProfSvc",
            "UserManager",
            "SamSs",
            "gpsvc",
            "Schedule",
            "CryptSvc",
            "Power",
            "Appinfo",
            "BFE",
            "MpsSvc",
            "Winmgmt",
            "nsi",
            "NlaSvc",
            "Dhcp",
            "LanmanWorkstation",
            "W32Time",
            "Netman",
            "Themes",
            "AudioEndpointBuilder",
            "Audiosrv",
            "ShellHWDetection",
            "CoreMessagingRegistrar",
            "StateRepository",
            "LSM",
            "AppXSvc",
            "ClipSVC",
            "VSS",
            "swprv",
            "WdNisSvc",
            "WinDefend",
            "SecurityHealthService",
            "mpssvc"
        };

        private static readonly HashSet<string> OptionalWindowsServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DiagTrack",
            "MapsBroker",
            "RetailDemo",
            "RemoteRegistry",
            "WbioSrvc",
            "WalletService",
            "XblAuthManager",
            "XblGameSave",
            "XboxGipSvc",
            "XboxNetApiSvc",
            "Fax",
            "PrintNotify",
            "WSearch",
            "TabletInputService",
            "PhoneSvc",
            "lfsvc",
            "AJRouter",
            "SSDPSRV",
            "upnphost",
            "WerSvc",
            "MapsBroker",
            "WMPNetworkSvc",
            "BthAvctpSvc",
            "dmwappushservice"
        };

        private static readonly string[] OptionalThirdPartyKeywords =
        {
            "update",
            "updater",
            "helper",
            "telemetry",
            "report",
            "crash",
            "assistant",
            "scheduler",
            "sync",
            "collector",
            "maintenance"
        };

        private static readonly string[] SecurityKeywords =
        {
            "defender",
            "security",
            "antivirus",
            "endpoint",
            "crowdstrike",
            "sentinel",
            "carbon",
            "falcon",
            "sophos",
            "symantec",
            "mcafee",
            "eset",
            "trend",
            "bitdefender",
            "kaspersky",
            "cylance",
            "cortex",
            "edr",
            "xdr"
        };

        private readonly LogService logService;

        public ServiceClassifier(LogService logService)
        {
            this.logService = logService;
        }

        public IList<ServiceScanResult> BuildResults(IEnumerable<ServiceConfigurationInfo> inventory, ServiceTuningLevel tuningLevel)
        {
            var services = inventory == null ? new List<ServiceConfigurationInfo>() : inventory.ToList();
            var byName = services.ToDictionary(item => item.ServiceName, item => item, StringComparer.OrdinalIgnoreCase);
            var protectedDependencies = BuildProtectedDependencyClosure(byName);
            var results = new List<ServiceScanResult>();

            foreach (var service in services.OrderBy(item => item.DisplayName ?? item.ServiceName, StringComparer.CurrentCultureIgnoreCase))
            {
                if (!ShouldSurface(service))
                {
                    continue;
                }

                var criticality = ClassifyCriticality(service, protectedDependencies);
                var hasDependents = service.Dependents.Count > 0;
                var canSafelyApply = CanSafelyApply(service, criticality);
                var suggestedAction = SuggestedActionKind.Keep;
                var rationale = BuildBaselineRationale(service, criticality, hasDependents);

                if (tuningLevel != ServiceTuningLevel.Off && canSafelyApply)
                {
                    var low = IsLowCandidate(service, hasDependents);
                    var medium = low || IsMediumCandidate(service, hasDependents);
                    var high = medium || IsHighCandidate(service, hasDependents, protectedDependencies);

                    if ((tuningLevel == ServiceTuningLevel.Low && low) ||
                        (tuningLevel == ServiceTuningLevel.Medium && medium) ||
                        (tuningLevel == ServiceTuningLevel.High && high))
                    {
                        suggestedAction = SuggestedActionKind.Disable;
                        rationale = rationale + " Vorgeschlagen zur Deaktivierung gemäß gewählter Dienstrichtlinie.";
                    }
                }

                results.Add(new ServiceScanResult
                {
                    Category = service.IsDriverService ? ScanCategory.Driver : ScanCategory.Service,
                    Mechanism = service.IsDriverService ? "Treiberdienst" : (service.IsDelayedAutoStart ? "Dienst (Delayed Auto Start)" : "Dienst (Auto Start)"),
                    Name = service.DisplayName,
                    SourcePath = PathHelper.NormalizeExecutablePath(service.BinaryPath),
                    TargetCommand = service.BinaryPath,
                    UserContext = "LocalSystem/Service",
                    StartType = service.IsDelayedAutoStart ? service.StartMode + " (Delayed)" : service.StartMode,
                    SignatureStatus = service.IsMicrosoftBinary ? "Microsoft oder Systempfad" : "Nicht-Microsoft oder unbekannt",
                    Publisher = string.IsNullOrWhiteSpace(service.Publisher) ? service.CompanyName : service.Publisher,
                    Sha256 = SafeComputeHash(service.BinaryPath),
                    Status = suggestedAction == SuggestedActionKind.Disable ? "Zur Vorschau ausgewählt" : "Beibehalten",
                    RiskScore = ScoreService(service, criticality, hasDependents, suggestedAction),
                    SuggestedAction = suggestedAction == SuggestedActionKind.Disable ? "Disable" : "Keep",
                    ChangeCapability = canSafelyApply ? ChangeCapability.SafeApply : ChangeCapability.ScanOnly,
                    Details = string.Format(CultureInfo.InvariantCulture, "Dienstname: {0}; Abhängigkeiten: {1}; Abhängige Dienste: {2}", service.ServiceName, string.Join(", ", service.Dependencies), string.Join(", ", service.Dependents)),
                    Rationale = rationale,
                    ServiceName = service.ServiceName,
                    DisplayName = service.DisplayName,
                    BinaryPath = service.BinaryPath,
                    IsDriverService = service.IsDriverService,
                    IsDelayedAutoStart = service.IsDelayedAutoStart,
                    HasDependents = hasDependents,
                    Dependents = string.Join(", ", service.Dependents),
                    Criticality = criticality,
                    ClassificationReason = rationale,
                    CompanyName = service.CompanyName
                });
            }

            return results;
        }

        private static bool ShouldSurface(ServiceConfigurationInfo service)
        {
            if (service.IsDriverService)
            {
                return true;
            }

            return string.Equals(service.StartMode, "Automatic", StringComparison.OrdinalIgnoreCase) || service.IsDelayedAutoStart;
        }

        private static HashSet<string> BuildProtectedDependencyClosure(IDictionary<string, ServiceConfigurationInfo> inventory)
        {
            var protectedSet = new HashSet<string>(CriticalAllowList, StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<string>(CriticalAllowList);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (!inventory.TryGetValue(current, out var info))
                {
                    continue;
                }

                foreach (var dependency in info.Dependencies)
                {
                    if (protectedSet.Add(dependency))
                    {
                        queue.Enqueue(dependency);
                    }
                }
            }

            return protectedSet;
        }

        private static ServiceCriticality ClassifyCriticality(ServiceConfigurationInfo service, ISet<string> protectedDependencies)
        {
            if (service.IsDriverService)
            {
                return ServiceCriticality.Driver;
            }

            if (CriticalAllowList.Contains(service.ServiceName))
            {
                return ServiceCriticality.Critical;
            }

            if (protectedDependencies.Contains(service.ServiceName))
            {
                return ServiceCriticality.Protected;
            }

            if (OptionalWindowsServices.Contains(service.ServiceName) && service.IsMicrosoftBinary)
            {
                return ServiceCriticality.OptionalWindows;
            }

            if (!service.IsMicrosoftBinary)
            {
                return ServiceCriticality.ThirdParty;
            }

            return ServiceCriticality.Unknown;
        }

        private static bool IsLowCandidate(ServiceConfigurationInfo service, bool hasDependents)
        {
            if (hasDependents || service.IsMicrosoftBinary || IsSecurityProduct(service))
            {
                return false;
            }

            return MatchesOptionalThirdPartyKeyword(service);
        }

        private static bool IsMediumCandidate(ServiceConfigurationInfo service, bool hasDependents)
        {
            if (hasDependents || IsSecurityProduct(service))
            {
                return false;
            }

            return service.IsMicrosoftBinary && OptionalWindowsServices.Contains(service.ServiceName) && !service.IsRunning;
        }

        private static bool IsHighCandidate(ServiceConfigurationInfo service, bool hasDependents, ISet<string> protectedDependencies)
        {
            if (hasDependents || IsSecurityProduct(service) || protectedDependencies.Contains(service.ServiceName))
            {
                return false;
            }

            if (service.IsMicrosoftBinary)
            {
                return OptionalWindowsServices.Contains(service.ServiceName);
            }

            return MatchesOptionalThirdPartyKeyword(service);
        }

        private static bool CanSafelyApply(ServiceConfigurationInfo service, ServiceCriticality criticality)
        {
            if (service.IsDriverService || criticality == ServiceCriticality.Critical || criticality == ServiceCriticality.Protected || IsSecurityProduct(service))
            {
                return false;
            }

            if (IsWindowsHostedService(service) && criticality != ServiceCriticality.OptionalWindows)
            {
                return false;
            }

            if (service.IsMicrosoftBinary)
            {
                return criticality == ServiceCriticality.OptionalWindows;
            }

            return true;
        }

        private static bool MatchesOptionalThirdPartyKeyword(ServiceConfigurationInfo service)
        {
            var text = BuildServiceSearchText(service);
            foreach (var keyword in OptionalThirdPartyKeywords)
            {
                if (text.Contains(keyword))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsSecurityProduct(ServiceConfigurationInfo service)
        {
            var text = BuildServiceSearchText(service);
            foreach (var keyword in SecurityKeywords)
            {
                if (text.Contains(keyword))
                {
                    return true;
                }
            }

            return false;
        }

        private static string BuildServiceSearchText(ServiceConfigurationInfo service)
        {
            return string.Join(" ", service.ServiceName, service.DisplayName, service.BinaryPath, service.Publisher, service.CompanyName).ToLowerInvariant();
        }

        private static bool IsWindowsHostedService(ServiceConfigurationInfo service)
        {
            var normalizedBinaryPath = PathHelper.NormalizeExecutablePath(service == null ? null : service.BinaryPath);
            return !string.IsNullOrWhiteSpace(normalizedBinaryPath) && PathHelper.IsUnderWindowsDirectory(normalizedBinaryPath);
        }

        private static string BuildBaselineRationale(ServiceConfigurationInfo service, ServiceCriticality criticality, bool hasDependents)
        {
            switch (criticality)
            {
                case ServiceCriticality.Critical:
                    return "Harte Schutzliste für Kernsystemdienste.";
                case ServiceCriticality.Protected:
                    return "Von kritischen Diensten transitiv benötigt.";
                case ServiceCriticality.Driver:
                    return "Treiberdienst wird nur berichtet und nicht automatisch deaktiviert.";
                case ServiceCriticality.OptionalWindows:
                    return hasDependents ? "Optionaler Windows-Dienst mit abhängigen Diensten." : "Optionaler Windows-Dienst ohne erkennbare Laufzeitnutzung.";
                case ServiceCriticality.ThirdParty:
                    return hasDependents ? "Drittanbieter-Dienst mit abhängigen Diensten." : "Drittanbieter-Dienst ohne abhängige Dienste.";
                default:
                    return "Keine aggressive Einstufung; vorsichtige Standardbehandlung.";
            }
        }

        private static int ScoreService(ServiceConfigurationInfo service, ServiceCriticality criticality, bool hasDependents, SuggestedActionKind suggestedAction)
        {
            var score = 5;

            if (!service.IsMicrosoftBinary)
            {
                score += 15;
            }

            if (criticality == ServiceCriticality.ThirdParty)
            {
                score += 10;
            }

            if (suggestedAction == SuggestedActionKind.Disable)
            {
                score += 15;
            }

            if (hasDependents)
            {
                score -= 10;
            }

            if (criticality == ServiceCriticality.Critical || criticality == ServiceCriticality.Protected || criticality == ServiceCriticality.Driver)
            {
                score = Math.Min(score, 15);
            }

            return Math.Max(0, Math.Min(100, score));
        }

        private static string SafeComputeHash(string commandLine)
        {
            var path = PathHelper.NormalizeExecutablePath(commandLine);
            return PathHelper.SafeFileExists(path) ? HashHelper.ComputeSha256(path) : string.Empty;
        }
    }
}
