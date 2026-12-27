using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AMUpdate.Windows.Downloads;

/// <summary>Asks Windows who signed a program file, and whether the signature is good.</summary>
internal static class FileSignature
{
    private const string OrganisationId = "2.5.4.10";

    private const string CommonNameId = "2.5.4.3";

    private static readonly Guid GenericVerify = new("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");

    /// <returns>The company on the certificate, or null if the file isn't signed, was changed after signing, or Windows doesn't trust the certificate.</returns>
    public static string? Company(string path)
    {
        if (!File.Exists(path) || Verify(path) != 0)
        {
            return null;
        }

        try
        {
#pragma warning disable SYSLIB0057 // The replacement can't read the certificate out of a signed program.
            using var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            var names = certificate.SubjectName.EnumerateRelativeDistinguishedNames().Where(n => !n.HasMultipleElements).ToList();
            return Name(OrganisationId) ?? Name(CommonNameId);

            string? Name(string id) => names.FirstOrDefault(n => n.GetSingleElementType().Value == id)?.GetSingleElementValue();
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The certificate isn't looked up in its maker's list of cancelled ones, because that needs another website to
    /// answer. The file's own fingerprint is checked as well, and that's the stricter test.
    /// </summary>
    private static int Verify(string path)
    {
        var file = new FileInfoToCheck { Size = (uint)Marshal.SizeOf<FileInfoToCheck>(), Path = path };
        var filePointer = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfoToCheck>());
        try
        {
            Marshal.StructureToPtr(file, filePointer, false);
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf<TrustData>(),
                UiChoice = 2, // none
                UnionChoice = 1, // a file
                File = filePointer,
                StateAction = 1, // verify
                ProviderFlags = 0x1000, // only what's already on this PC
            };
            var result = WinVerifyTrust(new IntPtr(-1), GenericVerify, ref data);
            data.StateAction = 2; // close
            _ = WinVerifyTrust(new IntPtr(-1), GenericVerify, ref data);
            return result;
        }
        finally
        {
            Marshal.DestroyStructure<FileInfoToCheck>(filePointer);
            Marshal.FreeHGlobal(filePointer);
        }
    }

    [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr window, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref TrustData data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfoToCheck
    {
        public uint Size;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Path;
        public IntPtr Handle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr PolicyCallback;
        public IntPtr SipClient;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr State;
        public IntPtr Url;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }
}
