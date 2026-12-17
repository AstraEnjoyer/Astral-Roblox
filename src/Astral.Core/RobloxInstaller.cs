using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;

namespace Astral.Core;

/// <summary>Hands installation to the official, signed Roblox bootstrapper on explicit request.</summary>
[SupportedOSPlatform("windows")]
internal static class RobloxInstaller
{
    private const string Source = "https://setup.rbxcdn.com/RobloxPlayerInstaller.exe";
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        MaxResponseContentBufferSize = 64 * 1024 * 1024,
        Timeout = TimeSpan.FromSeconds(90)
    };

    public static async Task RunAsync()
    {
        var bytes = await Client.GetByteArrayAsync(Source).ConfigureAwait(false);
        var folder = Directory.CreateTempSubdirectory("Astral-");
        var path = Path.Combine(folder.FullName, "RobloxPlayerInstaller.exe");
        try
        {
            await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);
            // Keep the file locked against changes from validation until the process exits.
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            VerifyPublisher(path);
            using var process = Process.Start(new ProcessStartInfo(path)
            {
                WorkingDirectory = folder.FullName,
                UseShellExecute = false
            }) ?? throw new InvalidOperationException("The Roblox installer could not start.");
            await process.WaitForExitAsync().ConfigureAwait(false);
            if (process.ExitCode != 0) throw new InvalidOperationException("Roblox setup did not complete.");
        }
        finally
        {
            try { File.Delete(path); folder.Delete(); }
            catch (IOException) { /* Setup may still be cleaning up. */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void VerifyPublisher(string path)
    {
        // WINTRUST_ACTION_GENERIC_VERIFY_V2 validates the embedded Authenticode signature
        // against Windows' trusted roots, including the hash of the executable.
        var policy = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var file = new TrustFile
        {
            Size = (uint)Marshal.SizeOf<TrustFile>(),
            Path = Marshal.StringToCoTaskMemUni(path)
        };
        var data = new TrustData
        {
            Size = (uint)Marshal.SizeOf<TrustData>(),
            StateAction = 1, // WTD_STATEACTION_VERIFY
            UiChoice = 2, // WTD_UI_NONE
            UnionChoice = 1, // WTD_CHOICE_FILE
            RevocationChecks = 1, // WTD_REVOKE_WHOLECHAIN
            File = Marshal.AllocCoTaskMem(Marshal.SizeOf<TrustFile>())
        };
        try
        {
            Marshal.StructureToPtr(file, data.File, false);
            if (WinVerifyTrust(-1, ref policy, ref data) != 0)
                throw new InvalidDataException("Windows could not verify the Roblox installer signature.");
            // Inspect the actual signer Windows verified, even for a multi-signed file.
            var provider = WTHelperProvDataFromStateData(data.State);
            var signer = provider == 0 ? 0 : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
            var cert = signer == 0 ? 0 : WTHelperGetProvCertFromChain(signer, 0);
            if (cert == 0) throw new InvalidDataException("No verified installer publisher.");
            var context = Marshal.PtrToStructure<ProviderCertificate>(cert).Context;
            if (context == 0) throw new InvalidDataException("Missing installer certificate.");
            using var publisher = new X509Certificate2(context);
            if (!publisher.GetNameInfo(X509NameType.SimpleName, false)
                    .Equals("Roblox Corporation", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected installer publisher.");
        }
        finally
        {
            if (data.State != 0)
            {
                data.StateAction = 2; // WTD_STATEACTION_CLOSE
                WinVerifyTrust(-1, ref policy, ref data);
            }
            Marshal.FreeCoTaskMem(data.File);
            Marshal.FreeCoTaskMem(file.Path);
        }
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int WinVerifyTrust(nint window, ref Guid action, ref TrustData data);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint WTHelperProvDataFromStateData(nint state);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint WTHelperGetProvSignerFromChain(nint provider, uint index, bool counterSigner, uint counterIndex);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint WTHelperGetProvCertFromChain(nint signer, uint index);

    // Only the first two fields of CRYPT_PROVIDER_CERT are needed.
    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderCertificate
    {
        public uint Size;
        public nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustFile
    {
        public uint Size;
        public nint Path, Handle, KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint Policy, Client;
        public uint UiChoice, RevocationChecks, UnionChoice;
        public nint File;
        public uint StateAction;
        public nint State, Url;
        public uint ProviderFlags, UiContext;
        public nint SignatureSettings;
    }
}
