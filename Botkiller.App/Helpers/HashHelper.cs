using System;
using System.IO;
using System.Security.Cryptography;

namespace Botkiller.App.Helpers
{
    public static class HashHelper
    {
        public static string ComputeSha256(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !PathHelper.SafeFileExists(path))
            {
                return string.Empty;
            }

            try
            {
                using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sha = SHA256.Create())
                {
                    var hash = sha.ComputeHash(stream);
                    return BitConverter.ToString(hash).Replace("-", string.Empty);
                }
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
