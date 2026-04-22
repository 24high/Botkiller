using System;
using System.Collections.Generic;
using System.Management;

namespace Botkiller.App.Services
{
    public sealed class WmiHelper
    {
        private readonly LogService logService;

        public WmiHelper(LogService logService)
        {
            this.logService = logService;
        }

        public IList<ManagementObject> ExecuteQuery(string scopePath, string query)
        {
            var results = new List<ManagementObject>();

            try
            {
                var scope = new ManagementScope(scopePath);
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(query)))
                using (var collection = searcher.Get())
                {
                    foreach (ManagementObject item in collection)
                    {
                        results.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                logService.Warn(string.Format("WMI-Abfrage fehlgeschlagen ({0}): {1}", query, ex.Message));
            }

            return results;
        }

        public object InvokeStaticMethod(string scopePath, string className, string methodName, ManagementBaseObject inputParameters)
        {
            try
            {
                using (var classObject = new ManagementClass(scopePath, className, null))
                {
                    var result = classObject.InvokeMethod(methodName, inputParameters, null);
                    return result;
                }
            }
            catch (Exception ex)
            {
                logService.Warn(string.Format("WMI-Methode {0}.{1} fehlgeschlagen: {2}", className, methodName, ex.Message));
                return null;
            }
        }
    }
}