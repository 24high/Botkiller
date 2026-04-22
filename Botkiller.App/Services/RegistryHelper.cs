using Botkiller.App.Models;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Botkiller.App.Services
{
    public sealed class RegistryHelper
    {
        private readonly LogService logService;

        public RegistryHelper(LogService logService)
        {
            this.logService = logService;
        }

        public IEnumerable<RegistryValueSnapshot> EnumerateValues(RegistryLocation location)
        {
            using (var key = OpenKey(location, false))
            {
                if (key == null)
                {
                    yield break;
                }

                foreach (var valueName in key.GetValueNames())
                {
                    object value;
                    RegistryValueKind kind;

                    try
                    {
                        value = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        kind = key.GetValueKind(valueName);
                    }
                    catch (Exception ex)
                    {
                        logService.Warn(string.Format(CultureInfo.InvariantCulture, "Konnte Registrywert {0} in {1} nicht lesen: {2}", valueName, location, ex.Message));
                        continue;
                    }

                    yield return new RegistryValueSnapshot
                    {
                        Location = location,
                        ValueName = valueName,
                        ValueKind = kind,
                        ValueData = value
                    };
                }
            }
        }

        public string[] GetSubKeyNames(RegistryLocation location)
        {
            using (var key = OpenKey(location, false))
            {
                return key == null ? new string[0] : key.GetSubKeyNames();
            }
        }

        public RegistryKey OpenKey(RegistryLocation location, bool writable)
        {
            try
            {
                var baseKey = OpenBaseKey(location.Hive, location.View);
                return baseKey.OpenSubKey(location.Path, writable);
            }
            catch (Exception ex)
            {
                logService.Warn(string.Format(CultureInfo.InvariantCulture, "Konnte Registryschlüssel {0} nicht öffnen: {1}", location, ex.Message));
                return null;
            }
        }

        public RegistryKey CreateKey(RegistryLocation location)
        {
            var baseKey = OpenBaseKey(location.Hive, location.View);
            return baseKey.CreateSubKey(location.Path);
        }

        public object GetValue(RegistryLocation location, string valueName, object defaultValue = null)
        {
            using (var key = OpenKey(location, false))
            {
                return key == null ? defaultValue : key.GetValue(valueName, defaultValue, RegistryValueOptions.DoNotExpandEnvironmentNames);
            }
        }

        public RegistryValueKind? GetValueKind(RegistryLocation location, string valueName)
        {
            using (var key = OpenKey(location, false))
            {
                if (key == null)
                {
                    return null;
                }

                try
                {
                    return key.GetValueKind(valueName);
                }
                catch
                {
                    return null;
                }
            }
        }

        public void SetValue(RegistryLocation location, string valueName, object value, RegistryValueKind kind)
        {
            using (var key = CreateKey(location))
            {
                key.SetValue(valueName, value, kind);
            }
        }

        public void DeleteValue(RegistryLocation location, string valueName)
        {
            using (var key = OpenKey(location, true))
            {
                if (key != null)
                {
                    key.DeleteValue(valueName, false);
                }
            }
        }

        public void DeleteKeyTree(RegistryLocation location)
        {
            if (location == null || string.IsNullOrWhiteSpace(location.Path))
            {
                return;
            }

            try
            {
                var separatorIndex = location.Path.LastIndexOf('\\');
                var parentPath = separatorIndex > 0 ? location.Path.Substring(0, separatorIndex) : string.Empty;
                var keyName = separatorIndex >= 0 ? location.Path.Substring(separatorIndex + 1) : location.Path;

                using (var baseKey = OpenBaseKey(location.Hive, location.View))
                {
                    if (baseKey == null || string.IsNullOrWhiteSpace(keyName))
                    {
                        return;
                    }

                    if (string.IsNullOrWhiteSpace(parentPath))
                    {
                        baseKey.DeleteSubKeyTree(keyName, false);
                        return;
                    }

                    using (var parentKey = baseKey.OpenSubKey(parentPath, true))
                    {
                        if (parentKey != null)
                        {
                            parentKey.DeleteSubKeyTree(keyName, false);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logService.Warn(string.Format(CultureInfo.InvariantCulture, "Konnte Registryschlüssel {0} nicht löschen: {1}", location, ex.Message));
            }
        }

        public void SetMultiStringValue(RegistryLocation location, string valueName, IEnumerable<string> values)
        {
            SetValue(location, valueName, values == null ? new string[0] : values.ToArray(), RegistryValueKind.MultiString);
        }

        public string SerializeValueData(object value)
        {
            if (value == null)
            {
                return string.Empty;
            }

            if (value is string[])
            {
                return string.Join("\u001F", (string[])value);
            }

            if (value is byte[])
            {
                return Convert.ToBase64String((byte[])value);
            }

            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        public object DeserializeValueData(string serialized, string kindName)
        {
            RegistryValueKind kind;
            if (!Enum.TryParse(kindName, true, out kind))
            {
                kind = RegistryValueKind.String;
            }

            switch (kind)
            {
                case RegistryValueKind.MultiString:
                    return string.IsNullOrEmpty(serialized) ? new string[0] : serialized.Split(new[] { "\u001F" }, StringSplitOptions.None);
                case RegistryValueKind.Binary:
                    return string.IsNullOrEmpty(serialized) ? new byte[0] : Convert.FromBase64String(serialized);
                case RegistryValueKind.DWord:
                    return int.TryParse(serialized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dwordValue) ? dwordValue : 0;
                case RegistryValueKind.QWord:
                    return long.TryParse(serialized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var qwordValue) ? qwordValue : 0L;
                default:
                    return serialized ?? string.Empty;
            }
        }

        public static RegistryViewKind[] GetViewsToScan()
        {
            return Environment.Is64BitOperatingSystem
                ? new[] { RegistryViewKind.Registry64, RegistryViewKind.Registry32 }
                : new[] { RegistryViewKind.Default };
        }

        public static string FormatValueData(object value)
        {
            if (value == null)
            {
                return string.Empty;
            }

            if (value is string[])
            {
                return string.Join("; ", (string[])value);
            }

            if (value is byte[])
            {
                return BitConverter.ToString((byte[])value);
            }

            return value.ToString();
        }

        private static RegistryKey OpenBaseKey(RegistryHiveName hive, RegistryViewKind viewKind)
        {
            var hiveValue = RegistryHive.LocalMachine;
            switch (hive)
            {
                case RegistryHiveName.CurrentUser:
                    hiveValue = RegistryHive.CurrentUser;
                    break;
                case RegistryHiveName.Users:
                    hiveValue = RegistryHive.Users;
                    break;
                case RegistryHiveName.ClassesRoot:
                    hiveValue = RegistryHive.ClassesRoot;
                    break;
            }

            var view = RegistryView.Default;
            switch (viewKind)
            {
                case RegistryViewKind.Registry32:
                    view = RegistryView.Registry32;
                    break;
                case RegistryViewKind.Registry64:
                    view = RegistryView.Registry64;
                    break;
            }

            return RegistryKey.OpenBaseKey(hiveValue, view);
        }
    }
}