using Botkiller.App.Helpers;
using Botkiller.App.Models;
using System;
using System.Collections.Generic;
using System.IO;

namespace Botkiller.App.Services
{
    public static class ForcedChangePolicy
    {
        private static readonly HashSet<AutorunItemType> ForceableAutorunTypes = new HashSet<AutorunItemType>
        {
            AutorunItemType.RegistryValue,
            AutorunItemType.RegistrySubKey,
            AutorunItemType.RegistryMultiStringEntry,
            AutorunItemType.StartupFolderFile,
            AutorunItemType.ScheduledTask,
            AutorunItemType.StartupApprovedState,
            AutorunItemType.AppxStartupTask
        };

        private static readonly HashSet<string> UnsupportedAutorunMechanisms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wmiPermanentEvents",
            "winsockProviders"
        };

        private static readonly HashSet<string> RequiresResolvedBinaryMechanisms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "appInitDlls",
            "appCertDlls",
            "browserHelperObjects",
            "previewHandlers",
            "namespaceExtensions",
            "shellExtensionsApproved",
            "explorerBars",
            "contextMenuHandlers",
            "iconOverlayHandlers",
            "copyHookHandlers",
            "propertySheetHandlers",
            "dragDropHandlers",
            "columnHandlers",
            "explorerVerbHandlers",
            "winlogonNotify",
            "activeSetup",
            "printMonitors",
            "portMonitors",
            "networkProviders",
            "logonScripts",
            "gpScripts",
            "runOnceEx"
        };

        private static readonly HashSet<string> ProtectedLsaPackages = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "kerberos",
            "msv1_0",
            "wdigest",
            "schannel",
            "tspkg",
            "pku2u",
            "cloudap",
            "negoexts",
            "scecli",
            "wlnotify",
            "livessp",
            "credssp",
            "cryptdll"
        };

        private static readonly HashSet<string> ProtectedNetworkProviders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "LanmanWorkstation",
            "webclient",
            "RDPNP",
            "P9NP"
        };

        public static bool IsChangeReviewCandidate(ScanResultItemBase item)
        {
            return item is AutorunItem || item is ServiceScanResult;
        }

        public static string DescribeForceChangeStatus(ScanResultItemBase item)
        {
            if (item == null)
            {
                return "Unbekannter Eintrag.";
            }

            if (!IsChangeReviewCandidate(item))
            {
                return "Nicht anwendbar.";
            }

            if (item.SupportsSafeApply)
            {
                return "Reversibel anwendbar, kein Erzwingen nötig.";
            }

            var assessment = Evaluate(item);
            return assessment.CanForceChange ? "Erzwingen nach Warnung möglich." : (assessment.Reason ?? string.Empty);
        }

        public static ForceChangeAssessment Evaluate(ScanResultItemBase item)
        {
            if (item == null)
            {
                return Block("Unbekannter Eintrag.");
            }

            if (item.SupportsSafeApply)
            {
                return new ForceChangeAssessment();
            }

            var service = item as ServiceScanResult;
            if (service != null)
            {
                return EvaluateService(service);
            }

            var autorun = item as AutorunItem;
            if (autorun != null)
            {
                return EvaluateAutorun(autorun);
            }

            return Block("Dieser Befundtyp bleibt berichtsbasiert.");
        }

        private static ForceChangeAssessment EvaluateService(ServiceScanResult service)
        {
            if (service.IsDriverService)
            {
                return Block("Treiberdienste bleiben auch bei Erzwingen geschützt.");
            }

            if (service.Criticality == ServiceCriticality.Critical || service.Criticality == ServiceCriticality.Protected || service.Criticality == ServiceCriticality.OptionalWindows || service.Criticality == ServiceCriticality.Driver)
            {
                return Block("Windows-geschützter Dienst bleibt auch bei Erzwingen gesperrt.");
            }

            if (IsMicrosoftLike(service.Publisher) || IsMicrosoftLike(service.CompanyName))
            {
                return Block("Microsoft-Dienst bleibt auch bei Erzwingen gesperrt.");
            }

            var binaryPath = NormalizePotentialFilePath(service.BinaryPath);
            if (!string.IsNullOrWhiteSpace(binaryPath) && PathHelper.IsUnderWindowsDirectory(binaryPath))
            {
                return Block("Dienstdatei liegt im Windows-Pfad und bleibt geschützt.");
            }

            return Allow();
        }

        private static ForceChangeAssessment EvaluateAutorun(AutorunItem item)
        {
            if (!ForceableAutorunTypes.Contains(item.ItemType))
            {
                return Block("Dieser notify-only Typ wird nicht automatisiert erzwungen.");
            }

            if (UnsupportedAutorunMechanisms.Contains(item.MechanismKey ?? string.Empty))
            {
                return Block("Dieser notify-only Mechanismus bleibt berichtsbasiert.");
            }

            if (IsProtectedWindowsAutorun(item))
            {
                return Block("Windows-Komponente ist durch die Schutzliste blockiert und kann nicht erzwungen werden.");
            }

            if (RequiresResolvedBinaryMechanisms.Contains(item.MechanismKey ?? string.Empty))
            {
                var path = GetPrimaryCandidatePath(item);
                if (string.IsNullOrWhiteSpace(path) && !IsMicrosoftLike(item.Publisher))
                {
                    return Block("Komponente lässt sich nicht sicher als Drittanbieter-Binärdatei verifizieren.");
                }
            }

            return Allow();
        }

        private static bool IsProtectedWindowsAutorun(AutorunItem item)
        {
            if (item == null)
            {
                return true;
            }

            if (IsMicrosoftLike(item.Publisher))
            {
                return true;
            }

            var path = GetPrimaryCandidatePath(item);
            if (!string.IsNullOrWhiteSpace(path) && PathHelper.IsUnderWindowsDirectory(path))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(item.OriginalFilePath) && PathHelper.IsUnderWindowsDirectory(item.OriginalFilePath))
            {
                return true;
            }

            switch ((item.MechanismKey ?? string.Empty).ToLowerInvariant())
            {
                case "winlogonshell":
                    return ContainsAny(item.TargetCommand, "explorer.exe");
                case "winlogonuserinit":
                    return ContainsAny(item.TargetCommand, "userinit.exe");
                case "bootexecute":
                    return ContainsAny(item.TargetCommand, "autocheck", "autochk");
                case "lsaauthenticationpackages":
                case "lsasecuritysupportproviders":
                case "lsanotificationpackages":
                    return MatchesProtectedLsaPackage(item.SerializedValueData) || MatchesProtectedLsaPackage(item.TargetCommand) || MatchesProtectedLsaPackage(item.Name);
                case "networkproviders":
                    return ProtectedNetworkProviders.Contains(item.Name ?? string.Empty);
                default:
                    return false;
            }
        }

        private static string GetPrimaryCandidatePath(AutorunItem item)
        {
            var originalFile = NormalizePotentialFilePath(item.OriginalFilePath);
            if (!string.IsNullOrWhiteSpace(originalFile))
            {
                return originalFile;
            }

            var targetPath = NormalizePotentialFilePath(item.TargetCommand);
            if (!string.IsNullOrWhiteSpace(targetPath))
            {
                return targetPath;
            }

            return NormalizePotentialFilePath(item.SourcePath);
        }

        private static string NormalizePotentialFilePath(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var normalized = PathHelper.NormalizeExecutablePath(value);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return string.Empty;
            }

            return normalized.StartsWith("\\\\", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(normalized)
                ? normalized
                : string.Empty;
        }

        private static bool MatchesProtectedLsaPackage(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            foreach (var token in value.Split(new[] { ';', ',', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (ProtectedLsaPackages.Contains(token.Trim()))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMicrosoftLike(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ContainsAny(string value, params string[] fragments)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            foreach (var fragment in fragments)
            {
                if (value.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static ForceChangeAssessment Allow()
        {
            return new ForceChangeAssessment
            {
                CanForceChange = true,
                Reason = "Erzwingen nach expliziter Warnung und frischem Backup möglich."
            };
        }

        private static ForceChangeAssessment Block(string reason)
        {
            return new ForceChangeAssessment
            {
                CanForceChange = false,
                Reason = reason ?? string.Empty
            };
        }
    }
}