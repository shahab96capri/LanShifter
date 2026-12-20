using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace LanShifter
{
    /// <summary>
    /// Publisher signature checks. LanShifter releases are not code-signed today; when the installed
    /// LanShifter.exe carries a valid Authenticode signature, an update must be signed by the same publisher.
    /// </summary>
    internal static class Authenticode
    {
        public enum State { Unsigned, Valid, Invalid }

        public static State Check(string path, out string subject)
        {
            subject = null;
            try
            {
                subject = new X509Certificate2(X509Certificate.CreateFromSignedFile(path)).Subject;
            }
            catch (Exception)
            {
                return State.Unsigned; // no embedded signature
            }
            return Verify(path) ? State.Valid : State.Invalid;
        }

        /// <summary>Null when the update may be installed, or the reason it may not.</summary>
        public static string CheckUpdate(string installedExe, string stagedExe)
        {
            var installed = Check(installedExe, out var installedSubject);
            if (installed != State.Valid)
                return null; // nothing to compare against
            var staged = Check(stagedExe, out var stagedSubject);
            if (staged != State.Valid)
                return "The update isn't signed by LanShifter's publisher.";
            if (!string.Equals(installedSubject, stagedSubject, StringComparison.Ordinal))
                return "The update is signed by a different publisher (" + stagedSubject + ").";
            return null;
        }

        private static bool Verify(string path)
        {
            var file = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)),
                pcwszFilePath = path,
            };
            IntPtr pFile = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            try
            {
                Marshal.StructureToPtr(file, pFile, false);
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = 2,            // WTD_UI_NONE
                    fdwRevocationChecks = 0,   // WTD_REVOKE_NONE
                    dwUnionChoice = 1,         // WTD_CHOICE_FILE
                    pFile = pFile,
                    dwStateAction = 0,
                    dwProvFlags = 0x00000080,  // WTD_CACHE_ONLY_URL_RETRIEVAL
                };
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
                return WinVerifyTrust(new IntPtr(-1), ref action, ref data) == 0;
            }
            finally
            {
                Marshal.FreeHGlobal(pFile);
            }
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WINTRUST_DATA data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }
    }
}
