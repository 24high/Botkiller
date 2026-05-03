using Botkiller.App.Helpers;
using Botkiller.App.Models;
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Botkiller.App.Services
{
    public sealed class SignatureVerifier
    {
        private readonly LogService logService;

        public SignatureVerifier(LogService logService)
        {
            this.logService = logService;
        }

        public SignatureVerificationResult VerifyFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !PathHelper.SafeFileExists(path))
            {
                return new SignatureVerificationResult
                {
                    State = SignatureState.Error,
                    ErrorMessage = "Datei fehlt."
                };
            }

            var fileInfo = new NativeMethods.WinTrustFileInfo
            {
                StructSize = (uint)Marshal.SizeOf(typeof(NativeMethods.WinTrustFileInfo)),
                FilePath = Marshal.StringToCoTaskMemUni(path),
                FileHandle = IntPtr.Zero,
                KnownSubject = IntPtr.Zero
            };

            IntPtr fileInfoPointer = IntPtr.Zero;
            IntPtr trustDataPointer = IntPtr.Zero;

            try
            {
                fileInfoPointer = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(NativeMethods.WinTrustFileInfo)));
                Marshal.StructureToPtr(fileInfo, fileInfoPointer, false);

                var trustData = new NativeMethods.WinTrustData
                {
                    StructSize = (uint)Marshal.SizeOf(typeof(NativeMethods.WinTrustData)),
                    PolicyCallbackData = IntPtr.Zero,
                    SIPClientData = IntPtr.Zero,
                    UIChoice = 2,
                    RevocationChecks = 0,
                    UnionChoice = 1,
                    FileInfoPtr = fileInfoPointer,
                    StateAction = 0,
                    StateData = IntPtr.Zero,
                    UrlReference = IntPtr.Zero,
                    ProvFlags = 0x00000010,
                    UIContext = 0,
                    SignatureSettings = IntPtr.Zero
                };

                trustDataPointer = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(NativeMethods.WinTrustData)));
                Marshal.StructureToPtr(trustData, trustDataPointer, false);

                var status = NativeMethods.WinVerifyTrust(IntPtr.Zero, NativeMethods.WinTrustActionGenericVerifyV2Guid, trustDataPointer);
                var certificate = TryGetCertificate(path);

                if (status == 0)
                {
                    var publisher = certificate != null ? certificate.GetNameInfo(X509NameType.SimpleName, false) : string.Empty;
                    var subject = certificate != null ? certificate.Subject : string.Empty;
                    var heuristicTestSigned = !string.IsNullOrWhiteSpace(subject) && subject.IndexOf("test", StringComparison.OrdinalIgnoreCase) >= 0;

                    return new SignatureVerificationResult
                    {
                        State = heuristicTestSigned ? SignatureState.HeuristicTestSigned : SignatureState.Valid,
                        Publisher = publisher,
                        Subject = subject,
                        IsTrusted = !heuristicTestSigned
                    };
                }

                return new SignatureVerificationResult
                {
                    State = status == unchecked((int)0x800B0100) ? SignatureState.Unsigned : SignatureState.Invalid,
                    Publisher = certificate != null ? certificate.GetNameInfo(X509NameType.SimpleName, false) : string.Empty,
                    Subject = certificate != null ? certificate.Subject : string.Empty,
                    ErrorMessage = string.Format("WinVerifyTrust-Status: 0x{0:X8}", status),
                    IsTrusted = false
                };
            }
            catch (Exception ex)
            {
                logService.Warn(string.Format("Signaturprüfung fehlgeschlagen für {0}: {1}", path, ex.Message));
                return new SignatureVerificationResult
                {
                    State = SignatureState.Error,
                    ErrorMessage = ex.Message
                };
            }
            finally
            {
                if (fileInfo.FilePath != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(fileInfo.FilePath);
                }

                if (fileInfoPointer != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(fileInfoPointer);
                }

                if (trustDataPointer != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(trustDataPointer);
                }
            }
        }

        private static X509Certificate2 TryGetCertificate(string path)
        {
            try
            {
                var certificate = X509Certificate.CreateFromSignedFile(path);
                return certificate == null ? null : new X509Certificate2(certificate);
            }
            catch
            {
                return null;
            }
        }
    }
}
