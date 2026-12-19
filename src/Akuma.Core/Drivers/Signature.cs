using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Akuma.Core.Drivers;

/// <summary>Who signed a file: Windows checks the signature (WinVerifyTrust), the organization comes from the certificate.</summary>
public static class Signature
{
    /// <summary>
    /// The organization (O=) of a valid signature, e.g. «NVIDIA Corporation»; null when the file is unsigned, changed or missing.
    /// <paramref name="checkRevocation"/> also asks whether the certificate was revoked (needs the internet; for the installer).
    /// </summary>
    public static string? Signer(string path, bool checkRevocation = false)
    {
        if (!File.Exists(path) || Verify(path, checkRevocation) != 0) return null;
        try
        {
#pragma warning disable SYSLIB0057 // the signer of a signed file; the replacement API needs .NET 9
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            return Organization(cert.SubjectName);
        }
        catch (CryptographicException) { return null; }
    }

    /// <summary>The value of the organization field itself (OID 2.5.4.10) — never another field that merely contains «O=».</summary>
    public static string? Organization(X500DistinguishedName name)
    {
        foreach (var rdn in name.EnumerateRelativeDistinguishedNames())
            if (!rdn.HasMultipleElements && rdn.GetSingleElementType().Value == "2.5.4.10")
                return rdn.GetSingleElementValue();
        return null;
    }

    static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfo
    {
        public uint cbStruct;
        public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData, pSIPClientData;
        public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData, pwszURLReference;
        public uint dwProvFlags, dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref TrustData data);

    const uint UiNone = 2, RevokeNone = 0, RevokeWholeChain = 1, ChoiceFile = 1, CacheOnlyUrlRetrieval = 0x1000;

    static int Verify(string path, bool checkRevocation)
    {
        var file = new FileInfo { cbStruct = (uint)Marshal.SizeOf<FileInfo>(), pcwszFilePath = path };
        var pFile = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
        try
        {
            Marshal.StructureToPtr(file, pFile, false);
            var data = new TrustData
            {
                cbStruct = (uint)Marshal.SizeOf<TrustData>(),
                dwUIChoice = UiNone,
                fdwRevocationChecks = checkRevocation ? RevokeWholeChain : RevokeNone,
                dwUnionChoice = ChoiceFile,
                pFile = pFile,
                dwProvFlags = checkRevocation ? 0 : CacheOnlyUrlRetrieval, // without revocation: no network, works offline and does not stall
            };
            return WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref data);
        }
        finally
        {
            Marshal.DestroyStructure<FileInfo>(pFile);
            Marshal.FreeHGlobal(pFile);
        }
    }
}
