using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Boekerhouden.Lezer;

/// <summary>
/// Sluit dit proces af op Windows, naast de job waar de app het in zet: het verlaagt zijn eigen betrouwbaarheid naar
/// "laag" (zoals een browser met zijn tabbladen doet). Daarna kan het geen bestanden, instellingen of vensters van de
/// gebruiker meer wijzigen en niet in het geheugen van de app kijken. Lezen van bestanden en verbinding maken kan nog wel;
/// daarvoor is een AppContainer nodig (beveiliging §4.15).
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class Windowsafscherming
{
    private const uint TokenAanpassen = 0x80 | 0x8;
    private const int Betrouwbaarheid = 25;
    private const uint Integriteit = 0x20;

    internal static bool Verlaag()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAanpassen, out var token))
        {
            return false;
        }

        try
        {
            if (!ConvertStringSidToSidW("S-1-16-4096", out var laag))
            {
                return false;
            }

            try
            {
                var label = new Label { Sid = laag, Kenmerken = Integriteit };
                return SetTokenInformation(token, Betrouwbaarheid, ref label, (uint)Marshal.SizeOf<Label>());
            }
            finally
            {
                _ = LocalFree(laag);
            }
        }
        finally
        {
            _ = CloseHandle(token);
        }
    }

    /// <summary>TOKEN_MANDATORY_LABEL.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Label
    {
        public nint Sid;
        public uint Kenmerken;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint proces, uint toegang, out nint token);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSidToSidW(string tekst, out nint sid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetTokenInformation(nint token, int soort, ref Label gegevens, uint lengte);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint geheugen);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint greep);
}
