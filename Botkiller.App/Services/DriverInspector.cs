using Botkiller.App.Helpers;
using Botkiller.App.Models;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;

namespace Botkiller.App.Services
{
    public sealed class DriverInspector
    {
        private readonly RegistryHelper registryHelper;
        private readonly WmiHelper wmiHelper;
        private readonly SignatureVerifier signatureVerifier;
        private readonly PeInspector peInspector;
        private readonly ServiceControllerFacade serviceControllerFacade;

        public DriverInspector(RegistryHelper registryHelper, WmiHelper wmiHelper, SignatureVerifier signatureVerifier, PeInspector peInspector, ServiceControllerFacade serviceControllerFacade)
        {
            this.registryHelper = registryHelper;
            this.wmiHelper = wmiHelper;
            this.signatureVerifier = signatureVerifier;
            this.peInspector = peInspector;
            this.serviceControllerFacade = serviceControllerFacade;
        }

        public IList<DriverInventoryRecord> EnumerateDrivers()
        {
            var serviceInventory = serviceControllerFacade.EnumerateServices(true).Where(item => item.IsDriverService).ToList();
            var wmiDrivers = wmiHelper.ExecuteQuery(@"\\.\root\cimv2", "SELECT Name, DisplayName, PathName, StartMode, ServiceType, State FROM Win32_SystemDriver");
            var wmiByName = wmiDrivers.ToDictionary(item => Convert.ToString(item["Name"], CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase);
            var loadedModules = EnumerateLoadedModules();
            var results = new List<DriverInventoryRecord>();
            var matchedLoaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var service in serviceInventory)
            {
                wmiByName.TryGetValue(service.ServiceName, out var wmi);
                var resolvedPath = NormalizeDriverPath(service.BinaryPath);
                var matchedLoadedPath = MatchLoadedModule(loadedModules, resolvedPath);
                if (!string.IsNullOrWhiteSpace(matchedLoadedPath))
                {
                    matchedLoaded.Add(matchedLoadedPath);
                }

                var record = new DriverInventoryRecord
                {
                    ServiceName = service.ServiceName,
                    DisplayName = service.DisplayName,
                    RegistryImagePath = service.BinaryPath,
                    WmiImagePath = wmi == null ? string.Empty : Convert.ToString(wmi["PathName"], CultureInfo.InvariantCulture),
                    LoadedModulePath = matchedLoadedPath,
                    ResolvedFilePath = resolvedPath,
                    StartMode = service.StartMode,
                    ServiceType = wmi == null ? "Driver" : Convert.ToString(wmi["ServiceType"], CultureInfo.InvariantCulture),
                    IsLoaded = !string.IsNullOrWhiteSpace(matchedLoadedPath),
                    FileExists = !string.IsNullOrWhiteSpace(resolvedPath) && PathHelper.SafeFileExists(resolvedPath),
                    IsBootStart = string.Equals(service.StartMode, "Boot", StringComparison.OrdinalIgnoreCase) || string.Equals(service.StartMode, "System", StringComparison.OrdinalIgnoreCase),
                    IsMinifilter = TryGetMinifilterAltitude(service.ServiceName, out var altitude),
                    MinifilterAltitude = altitude,
                    PeInspection = !string.IsNullOrWhiteSpace(resolvedPath) && PathHelper.SafeFileExists(resolvedPath) ? peInspector.Inspect(resolvedPath) : new PeInspectionResult()
                };

                if (record.FileExists)
                {
                    var verification = signatureVerifier.VerifyFile(resolvedPath);
                    record.SignatureStatus = verification.State.ToString();
                    record.Publisher = verification.Publisher ?? string.Empty;
                    record.Sha256 = HashHelper.ComputeSha256(resolvedPath);
                }
                else
                {
                    record.SignatureStatus = "Datei fehlt";
                    record.Publisher = string.Empty;
                    record.Sha256 = string.Empty;
                }

                results.Add(record);
            }

            foreach (var loadedModule in loadedModules)
            {
                if (matchedLoaded.Contains(loadedModule))
                {
                    continue;
                }

                var normalized = NormalizeDriverPath(loadedModule);
                results.Add(new DriverInventoryRecord
                {
                    ServiceName = PathHelper.SafeGetFileNameWithoutExtension(normalized),
                    DisplayName = "Geladener Treiber ohne eindeutige Dienstzuordnung",
                    LoadedModulePath = loadedModule,
                    ResolvedFilePath = normalized,
                    IsLoaded = true,
                    FileExists = PathHelper.SafeFileExists(normalized),
                    SignatureStatus = PathHelper.SafeFileExists(normalized) ? signatureVerifier.VerifyFile(normalized).State.ToString() : "Datei fehlt",
                    Publisher = PathHelper.SafeFileExists(normalized) ? signatureVerifier.VerifyFile(normalized).Publisher : string.Empty,
                    Sha256 = PathHelper.SafeFileExists(normalized) ? HashHelper.ComputeSha256(normalized) : string.Empty,
                    PeInspection = PathHelper.SafeFileExists(normalized) ? peInspector.Inspect(normalized) : new PeInspectionResult()
                });
            }

            return results;
        }

        private static IList<string> EnumerateLoadedModules()
        {
            uint needed;
            NativeMethods.EnumDeviceDrivers(new IntPtr[0], 0, out needed);
            if (needed == 0)
            {
                return new List<string>();
            }

            var count = (int)(needed / IntPtr.Size);
            var addresses = new IntPtr[count];
            if (!NativeMethods.EnumDeviceDrivers(addresses, needed, out needed))
            {
                return new List<string>();
            }

            var results = new List<string>();
            foreach (var address in addresses)
            {
                var buffer = new StringBuilder(1024);
                if (NativeMethods.GetDeviceDriverFileName(address, buffer, (uint)buffer.Capacity) > 0)
                {
                    results.Add(buffer.ToString());
                }
            }

            return results;
        }

        private bool TryGetMinifilterAltitude(string serviceName, out string altitude)
        {
            altitude = string.Empty;
            var instances = new RegistryLocation { Hive = RegistryHiveName.LocalMachine, View = RegistryViewKind.Default, Path = @"SYSTEM\CurrentControlSet\Services\" + serviceName + @"\Instances" };
            var defaultInstance = Convert.ToString(registryHelper.GetValue(instances, "DefaultInstance", string.Empty), CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(defaultInstance))
            {
                return false;
            }

            var instanceLocation = new RegistryLocation { Hive = instances.Hive, View = instances.View, Path = instances.Path + "\\" + defaultInstance };
            altitude = Convert.ToString(registryHelper.GetValue(instanceLocation, "Altitude", string.Empty), CultureInfo.InvariantCulture);
            return true;
        }

        private static string NormalizeDriverPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            var normalized = PathHelper.NormalizeExecutablePath(rawPath.Replace("\\SystemRoot\\", Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\").Replace(@"\SystemRoot\", Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\"));
            if (normalized.StartsWith("\\??\\", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring(4);
            }

            return normalized;
        }

        private static string MatchLoadedModule(IEnumerable<string> loadedModules, string normalizedPath)
        {
            if (string.IsNullOrWhiteSpace(normalizedPath))
            {
                return string.Empty;
            }

            var fileName = PathHelper.SafeGetFileName(normalizedPath);
            return loadedModules.FirstOrDefault(module => string.Equals(PathHelper.SafeGetFileName(NormalizeDriverPath(module)), fileName, StringComparison.OrdinalIgnoreCase));
        }
    }
}
