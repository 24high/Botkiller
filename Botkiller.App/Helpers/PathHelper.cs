using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Botkiller.App.Helpers
{
    public static class PathHelper
    {
        private const string SystemRootPrefix = "\\SystemRoot\\";
        private const string NtPathPrefix = "\\??\\";
        private static readonly Regex ExecutableRegex = new Regex(@"^(?:""(?<quoted>[^""]+)""|(?<plain>[^\s]+))(?:\s+.*)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static string ExpandPath(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return string.Empty;
            }

            var expanded = Environment.ExpandEnvironmentVariables(input.Trim());
            if (expanded.StartsWith(NtPathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                expanded = expanded.Substring(NtPathPrefix.Length);
            }

            if (expanded.StartsWith(SystemRootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                var relativePath = expanded.Substring(SystemRootPrefix.Length).TrimStart('\\');
                return Path.Combine(windowsDirectory, relativePath);
            }

            return expanded;
        }

        public static string NormalizeExecutablePath(string commandOrPath)
        {
            if (string.IsNullOrWhiteSpace(commandOrPath))
            {
                return string.Empty;
            }

            var expanded = ExpandPath(commandOrPath);
            var match = ExecutableRegex.Match(expanded);
            if (match.Success)
            {
                var value = match.Groups["quoted"].Success ? match.Groups["quoted"].Value : match.Groups["plain"].Value;
                return TrimTrailingArtifacts(value);
            }

            return TrimTrailingArtifacts(expanded);
        }

        public static string SafeGetDirectoryName(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetDirectoryName(path) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static bool IsUnderWindowsDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return path.StartsWith(windowsDir, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsPotentiallySystemBinary(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var normalized = NormalizeExecutablePath(path);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return false;
            }

            return IsUnderWindowsDirectory(normalized) || normalized.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase);
        }

        private static string TrimTrailingArtifacts(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            return value.Trim().Trim('"').TrimEnd(',');
        }
    }
}