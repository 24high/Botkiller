using Botkiller.App.Helpers;
using Botkiller.App.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace Botkiller.App.Services
{
    public sealed class ServiceControllerFacade
    {
        private readonly LogService logService;
        private readonly SignatureVerifier signatureVerifier;

        public ServiceControllerFacade(LogService logService, SignatureVerifier signatureVerifier)
        {
            this.logService = logService;
            this.signatureVerifier = signatureVerifier;
        }

        public IList<ServiceConfigurationInfo> EnumerateServices(bool includeDrivers)
        {
            var results = new List<ServiceConfigurationInfo>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var controller in ServiceController.GetServices())
            {
                AddService(results, seen, controller.ServiceName, false);
            }

            if (includeDrivers)
            {
                foreach (var controller in ServiceController.GetDevices())
                {
                    AddService(results, seen, controller.ServiceName, true);
                }
            }

            return results;
        }

        public ServiceConfigurationInfo GetConfiguration(string serviceName)
        {
            using (var controller = new ServiceController(serviceName))
            {
                return ReadConfiguration(controller, null);
            }
        }

        public void DisableService(string serviceName)
        {
            using (var controller = new ServiceController(serviceName))
            {
                TryStop(controller);
            }

            SetServiceStartMode(serviceName, 4, false);
        }

        public void RestoreServiceStartMode(string serviceName, string startMode, bool delayedAutoStart)
        {
            SetServiceStartMode(serviceName, ParseStartMode(startMode), delayedAutoStart);
        }

        private void AddService(IList<ServiceConfigurationInfo> results, ISet<string> seen, string serviceName, bool isDriverHint)
        {
            if (!seen.Add(serviceName))
            {
                return;
            }

            try
            {
                using (var controller = new ServiceController(serviceName))
                {
                    var info = ReadConfiguration(controller, isDriverHint);
                    if (info != null)
                    {
                        results.Add(info);
                    }
                }
            }
            catch (Exception ex)
            {
                logService.Warn(string.Format(CultureInfo.InvariantCulture, "Dienst {0} konnte nicht gelesen werden: {1}", serviceName, ex.Message));
            }
        }

        private ServiceConfigurationInfo ReadConfiguration(ServiceController controller, bool? isDriverHint)
        {
            var managerHandle = NativeMethods.OpenSCManager(null, null, NativeMethods.ScManagerConnect);
            if (managerHandle == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                var serviceHandle = NativeMethods.OpenService(managerHandle, controller.ServiceName, NativeMethods.ServiceQueryConfig | NativeMethods.ServiceEnumerateDependents | NativeMethods.ServiceQueryStatus);
                if (serviceHandle == IntPtr.Zero)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                try
                {
                    var queryConfig = QueryServiceConfig(serviceHandle);
                    var delayed = QueryDelayedAutoStart(serviceHandle);
                    var binaryPath = Marshal.PtrToStringUni(queryConfig.BinaryPathName) ?? string.Empty;
                    var normalizedBinaryPath = PathHelper.NormalizeExecutablePath(binaryPath);
                    var publisher = string.Empty;
                    var companyName = string.Empty;
                    var isMicrosoft = false;

                    if (!string.IsNullOrWhiteSpace(normalizedBinaryPath) && PathHelper.SafeFileExists(normalizedBinaryPath))
                    {
                        var verification = signatureVerifier.VerifyFile(normalizedBinaryPath);
                        publisher = verification.Publisher ?? string.Empty;
                        try
                        {
                            var fileVersion = FileVersionInfo.GetVersionInfo(normalizedBinaryPath);
                            companyName = fileVersion.CompanyName ?? string.Empty;
                        }
                        catch
                        {
                            companyName = string.Empty;
                        }

                        isMicrosoft = publisher.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0 || companyName.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0 || PathHelper.IsUnderWindowsDirectory(normalizedBinaryPath);
                    }

                    var info = new ServiceConfigurationInfo
                    {
                        ServiceName = controller.ServiceName,
                        DisplayName = controller.DisplayName,
                        Description = string.Empty,
                        BinaryPath = binaryPath,
                        StartMode = MapStartMode(queryConfig.StartType),
                        IsDelayedAutoStart = delayed,
                        IsDriverService = isDriverHint ?? IsDriverServiceType(queryConfig.ServiceType),
                        IsRunning = controller.Status == ServiceControllerStatus.Running,
                        IsMicrosoftBinary = isMicrosoft,
                        Publisher = publisher,
                        CompanyName = companyName,
                        RawServiceType = queryConfig.ServiceType,
                        RawStartType = queryConfig.StartType
                    };

                    foreach (var dependency in controller.ServicesDependedOn)
                    {
                        info.Dependencies.Add(dependency.ServiceName);
                    }

                    foreach (var dependent in controller.DependentServices)
                    {
                        info.Dependents.Add(dependent.ServiceName);
                    }

                    return info;
                }
                finally
                {
                    NativeMethods.CloseServiceHandle(serviceHandle);
                }
            }
            finally
            {
                NativeMethods.CloseServiceHandle(managerHandle);
            }
        }

        private void TryStop(ServiceController controller)
        {
            try
            {
                if (controller.Status != ServiceControllerStatus.Stopped && controller.CanStop)
                {
                    controller.Stop();
                    controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                }
            }
            catch (Exception ex)
            {
                logService.Warn(string.Format(CultureInfo.InvariantCulture, "Dienst {0} konnte vor dem Deaktivieren nicht gestoppt werden: {1}", controller.ServiceName, ex.Message));
            }
        }

        private void SetServiceStartMode(string serviceName, uint startMode, bool delayedAutoStart)
        {
            var managerHandle = NativeMethods.OpenSCManager(null, null, NativeMethods.ScManagerAllAccess);
            if (managerHandle == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                var serviceHandle = NativeMethods.OpenService(managerHandle, serviceName, NativeMethods.ServiceAllAccess);
                if (serviceHandle == IntPtr.Zero)
                {
                    var openError = Marshal.GetLastWin32Error();
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "Dienst {0} konnte nicht geöffnet werden: {1}", serviceName, new Win32Exception(openError).Message));
                }

                try
                {
                    if (!NativeMethods.ChangeServiceConfig(serviceHandle, NativeMethods.ServiceNoChange, startMode, NativeMethods.ServiceNoChange, null, null, IntPtr.Zero, null, null, null, null))
                    {
                        var changeError = Marshal.GetLastWin32Error();
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "Dienst {0} konnte nicht konfiguriert werden: {1}", serviceName, new Win32Exception(changeError).Message));
                    }

                    var delayedInfo = new NativeMethods.ServiceDelayedAutoStartInfo
                    {
                        IsDelayedAutoStart = delayedAutoStart && startMode == 2
                    };

                    if (!NativeMethods.ChangeServiceConfig2(serviceHandle, NativeMethods.ServiceConfigDelayedAutoStartInfo, ref delayedInfo))
                    {
                        var error = Marshal.GetLastWin32Error();
                        if (error != 0)
                        {
                            logService.Warn(string.Format(CultureInfo.InvariantCulture, "Delayed-Auto-Start für Dienst {0} konnte nicht gesetzt werden: {1}", serviceName, new Win32Exception(error).Message));
                        }
                    }
                }
                finally
                {
                    NativeMethods.CloseServiceHandle(serviceHandle);
                }
            }
            finally
            {
                NativeMethods.CloseServiceHandle(managerHandle);
            }
        }

        private static NativeMethods.QueryServiceConfigStruct QueryServiceConfig(IntPtr serviceHandle)
        {
            uint bytesNeeded;
            NativeMethods.QueryServiceConfig(serviceHandle, IntPtr.Zero, 0, out bytesNeeded);
            if (Marshal.GetLastWin32Error() != NativeMethods.ErrorInsufficientBuffer)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            var pointer = Marshal.AllocHGlobal((int)bytesNeeded);
            try
            {
                if (!NativeMethods.QueryServiceConfig(serviceHandle, pointer, bytesNeeded, out bytesNeeded))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                return (NativeMethods.QueryServiceConfigStruct)Marshal.PtrToStructure(pointer, typeof(NativeMethods.QueryServiceConfigStruct));
            }
            finally
            {
                Marshal.FreeHGlobal(pointer);
            }
        }

        private static bool QueryDelayedAutoStart(IntPtr serviceHandle)
        {
            uint bytesNeeded;
            NativeMethods.QueryServiceConfig2(serviceHandle, NativeMethods.ServiceConfigDelayedAutoStartInfo, IntPtr.Zero, 0, out bytesNeeded);
            var error = Marshal.GetLastWin32Error();
            if (error != NativeMethods.ErrorInsufficientBuffer)
            {
                return false;
            }

            var pointer = Marshal.AllocHGlobal((int)bytesNeeded);
            try
            {
                if (!NativeMethods.QueryServiceConfig2(serviceHandle, NativeMethods.ServiceConfigDelayedAutoStartInfo, pointer, bytesNeeded, out bytesNeeded))
                {
                    return false;
                }

                var delayedInfo = (NativeMethods.ServiceDelayedAutoStartInfo)Marshal.PtrToStructure(pointer, typeof(NativeMethods.ServiceDelayedAutoStartInfo));
                return delayedInfo.IsDelayedAutoStart;
            }
            finally
            {
                Marshal.FreeHGlobal(pointer);
            }
        }

        private static bool IsDriverServiceType(uint serviceType)
        {
            return (serviceType & 0x1) != 0 || (serviceType & 0x2) != 0 || (serviceType & 0x8) != 0;
        }

        private static string MapStartMode(uint startType)
        {
            switch (startType)
            {
                case 0:
                    return "Boot";
                case 1:
                    return "System";
                case 2:
                    return "Automatic";
                case 3:
                    return "Manual";
                case 4:
                    return "Disabled";
                default:
                    return startType.ToString(CultureInfo.InvariantCulture);
            }
        }

        private static uint ParseStartMode(string startMode)
        {
            switch ((startMode ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "boot":
                    return 0;
                case "system":
                    return 1;
                case "automatic":
                case "auto":
                    return 2;
                case "manual":
                    return 3;
                case "disabled":
                    return 4;
                default:
                    return 3;
            }
        }
    }
}
