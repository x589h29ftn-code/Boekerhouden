using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Boekerhouden.Lezer;

/// <summary>
/// Sluit dit proces af op Linux, met wat de kernel daarvoor heeft en zonder extra programma's of rechten. In twee stappen:
/// <list type="number">
/// <item><see cref="Voorbereiden"/>: grenzen aan rekentijd en geheugen, en Landlock: alleen de eigen programmabestanden en
/// de bibliotheken van het systeem zijn nog te lezen, schrijven kan nergens. Landlock geldt per thread en .NET heeft er bij
/// het starten al een paar; daarom start het programma zichzelf daarna opnieuw (<c>execve</c>), en dan geldt het voor alles.</item>
/// <item><see cref="Afsluiten"/>, in dat nieuwe programma: seccomp voor alle threads tegelijk. Geen netwerk, geen andere
/// programma's, niet meekijken in andere processen, geen rechten van bestanden wijzigen.</item>
/// </list>
/// Kan een kernel iets niet, dan gaat het lezen door met wat wel kan en meldt het proces dat aan de app.
/// </summary>
[SupportedOSPlatform("linux")]
internal static unsafe partial class Linuxafscherming
{
    private const nint LandlockMaak = 444;
    private const nint LandlockRegel = 445;
    private const nint LandlockPastoe = 446;
    private const nint Sluitbereik = 436;

    private const int GeenNieuweRechten = 38;

    private const ulong Uitvoeren = 1 << 0;
    private const ulong Lezen = 1 << 2;
    private const ulong MapLezen = 1 << 3;

    private const int LimietRekentijd = 0;
    private const int LimietGeheugen = 2;
    private const int LimietDump = 4;

    /// <summary>De systeemaanroepen hebben op x86-64 en arm64 andere nummers; een ander type processor krijgt geen seccomp.</summary>
    private static readonly bool Arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    private static readonly bool Bekend = Arm || RuntimeInformation.ProcessArchitecture == Architecture.X64;

    /// <summary>Welke versie van Landlock de kernel heeft; 0 als het er niet is of uitstaat.</summary>
    internal static int Landlockversie => Math.Max(0, (int)syscall(LandlockMaak, 0, 0, 1, 0, 0));

    /// <summary>
    /// Stap 1. Geeft terug of de afscherming van bestanden gelukt is; daarna hoort <see cref="Opnieuw"/>.
    /// </summary>
    /// <param name="tesseract">Tesseract mag gelezen en gestart worden; leeg als het niet nodig is.</param>
    internal static bool Voorbereiden(long geheugen, string? tesseract)
    {
        // Als het geheugen van de machine op is, gaat dit proces eerst en niet de app of de database.
        try
        {
            File.WriteAllText("/proc/self/oom_score_adj", "1000");
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            // Mag hier niet: geen probleem.
        }

        Begrens(LimietDump, 0);
        // Alleen voor als de app wegvalt: de app bewaakt de tijd zelf, en een stapel van 500 scans mag uren rekenen.
        Begrens(LimietRekentijd, 6 * 3600);
        Begrens(LimietGeheugen, (ulong)geheugen);

        // Alles wat van de app nog openstaat (niet stdin, stdout en stderr), gaat dicht bij het opnieuw starten.
        _ = syscall(Sluitbereik, 3, unchecked((nint)uint.MaxValue), 4, 0, 0);

        // Nooit meer rechten dan nu, ook niet via een programma met setuid; zonder dit weigert de kernel de rest.
        return prctl(GeenNieuweRechten, 1, 0, 0, 0) == 0 && Landlock(tesseract);
    }

    /// <summary>Lager dan de grens bij het starten: het document bepaalt hoeveel geheugen er nodig is.</summary>
    internal static bool Geheugengrens(long geheugen) => Begrens(LimietGeheugen, (ulong)geheugen);

    private static bool Begrens(int soort, ulong waarde)
    {
        ulong* huidig = stackalloc ulong[2];
        if (getrlimit(soort, huidig) != 0)
        {
            return false;
        }

        ulong* nieuw = stackalloc ulong[2];
        nieuw[0] = nieuw[1] = Math.Min(waarde, huidig[1]);
        return setrlimit(soort, nieuw) == 0;
    }

    private static bool Landlock(string? tesseract)
    {
        var versie = Landlockversie;
        if (versie == 0)
        {
            return false;
        }

        // Alles verbieden wat deze kernel kan verbieden: 13 rechten in versie 1, plus verplaatsen (2), inkorten (3) en
        // apparaten (5); netwerk (4) en signalen en abstracte sockets (6).
        ulong* wat = stackalloc ulong[3];
        wat[0] = (1UL << (versie switch { 1 => 13, 2 => 14, < 5 => 15, _ => 16 })) - 1;
        wat[1] = versie >= 4 ? 3UL : 0;
        wat[2] = versie >= 6 ? 3UL : 0;
        var regels = (int)syscall(LandlockMaak, (nint)wat, 3 * sizeof(ulong), 0, 0, 0);
        if (regels < 0)
        {
            return false;
        }

        try
        {
            foreach (var (pad, rechten) in Toegestaan(tesseract))
            {
                Regel(regels, pad, rechten);
            }

            return syscall(LandlockPastoe, regels, 0, 0, 0, 0) == 0;
        }
        finally
        {
            _ = close(regels);
        }
    }

    /// <summary>
    /// Wat het proces nog mag lezen: .NET, de bibliotheken van het systeem en van de app zelf een voor een de
    /// programmabestanden. Niet de map van de app: daar kunnen instellingen met een wachtwoord of de database staan.
    /// </summary>
    private static IEnumerable<(string Pad, ulong Rechten)> Toegestaan(string? tesseract)
    {
        const ulong Map = Lezen | MapLezen;
        foreach (var map in (string[])["/lib", "/lib64", "/usr/lib", "/usr/lib64", "/usr/share/zoneinfo", "/usr/share/icu", "/etc/dotnet", "/sys/devices/system/cpu", "/sys/fs/cgroup"])
        {
            yield return (map, Map);
        }

        if (Path.GetDirectoryName(RuntimeEnvironment.GetRuntimeDirectory().TrimEnd('/')) is { } framework
            && Path.GetFullPath(Path.Combine(framework, "..", "..")) is var wortel && Directory.Exists(Path.Combine(wortel, "host", "fxr")))
        {
            yield return (wortel, Map);
        }

        // /etc/passwd (gebruikersnamen, geen wachtwoorden): het lezen van Excel vraagt de naam van de gebruiker op.
        foreach (var bestand in (string[])["/etc/passwd", "/etc/ld.so.cache", "/etc/localtime", "/dev/null", "/dev/zero", "/dev/urandom", "/dev/random", "/proc/meminfo", "/proc/cpuinfo", "/proc/stat"])
        {
            yield return (bestand, Lezen);
        }

        yield return ("/proc/self", Map);

        foreach (var bestand in Programmabestanden(AppContext.BaseDirectory))
        {
            yield return (bestand, Lezen);
        }

        // Starten: alleen dit programma zelf (één keer, hierna) met de lader van het systeem, en eventueel Tesseract.
        foreach (var programma in (string?[])[Environment.ProcessPath, "/lib64/ld-linux-x86-64.so.2", "/lib/ld-linux-aarch64.so.1", "/lib/ld-musl-x86_64.so.1", "/lib/ld-musl-aarch64.so.1", tesseract])
        {
            if (programma is not null)
            {
                yield return (programma, Lezen | Uitvoeren);
            }
        }

        if (tesseract is not null)
        {
            foreach (var map in (string?[])["/usr/share/tesseract-ocr", "/usr/share/tessdata", "/usr/local/share/tessdata", "/usr/local/lib", Environment.GetEnvironmentVariable("TESSDATA_PREFIX")])
            {
                if (!string.IsNullOrEmpty(map))
                {
                    yield return (map, Map);
                }
            }
        }
    }

    /// <summary>De bibliotheken, de modellen van de tekstherkenning en de twee bestanden waarmee .NET dit programma start.</summary>
    internal static IEnumerable<string> Programmabestanden(string map)
    {
        var modellen = Path.Combine(map, "models") + Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(map, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.None })
            .Where(b => Path.GetExtension(b) is ".dll" or ".so" || Path.GetFileName(b).Contains(".so.", StringComparison.Ordinal)
                || Path.GetFileName(b).StartsWith("Sifer.Lezer", StringComparison.Ordinal) || b.StartsWith(modellen, StringComparison.Ordinal));
    }

    private static void Regel(int regels, string pad, ulong rechten)
    {
        const int AlleenPad = 0x200000;
        const int SluitBijStart = 0x80000;
        var bestand = open(pad, AlleenPad | SluitBijStart);
        if (bestand < 0)
        {
            // Bestaat hier niet.
            return;
        }

        try
        {
            // Op een bestand gelden alleen de rechten van een bestand.
            if (File.Exists(pad))
            {
                rechten &= Uitvoeren | Lezen;
            }

            byte* regel = stackalloc byte[12];
            *(ulong*)regel = rechten;
            *(int*)(regel + 8) = bestand;
            _ = syscall(LandlockRegel, regels, 1, (nint)regel, 0, 0);
        }
        finally
        {
            _ = close(bestand);
        }
    }

    /// <summary>Start dit programma opnieuw in hetzelfde proces, nu met de afscherming voor alle threads. Komt alleen terug als het niet lukt.</summary>
    internal static void Opnieuw(string merk)
    {
        var argumenten = File.ReadAllBytes("/proc/self/cmdline");
        var omgeving = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
            .Select(v => $"{v.Key}={v.Value}").Append(merk);
        var programma = Encoding.UTF8.GetBytes(Environment.ProcessPath! + "\0");
        var omgevingsblok = Encoding.UTF8.GetBytes(string.Concat(omgeving.Select(v => v + "\0")));
        fixed (byte* p = programma, a = argumenten, o = omgevingsblok)
        {
            _ = execve(p, Lijst(a, argumenten.Length), Lijst(o, omgevingsblok.Length));
        }
    }

    /// <summary>Van "a\0b\0" naar een lijst met verwijzingen die op nul eindigt; blijft bestaan tot het programma opnieuw start.</summary>
    private static byte** Lijst(byte* blok, int lengte)
    {
        var aantal = new ReadOnlySpan<byte>(blok, lengte).Count((byte)0);
        var lijst = (byte**)NativeMemory.AllocZeroed((nuint)(aantal + 1), (nuint)sizeof(byte*));
        var (begin, n) = (0, 0);
        for (var i = 0; i < lengte; i++)
        {
            if (blok[i] == 0)
            {
                lijst[n++] = blok + begin;
                begin = i + 1;
            }
        }

        return lijst;
    }

    /// <summary>
    /// Stap 2: de systeemaanroepen die een documentlezer nooit nodig heeft, geven vanaf nu "mag niet". Een lijst van wat
    /// niet mag, en niet van wat wel mag: .NET en de rekenbibliotheken gebruiken er honderden, en die wisselen per versie.
    /// </summary>
    /// <param name="programmas">Mag het proces Tesseract starten? Dat programma houdt dezelfde afscherming.</param>
    internal static bool Afsluiten(bool programmas)
    {
        if (!Bekend || prctl(GeenNieuweRechten, 1, 0, 0, 0) != 0)
        {
            return false;
        }

        const ushort Laad = 0x20;
        const ushort Gelijk = 0x15;
        const ushort Minstens = 0x35;
        const ushort Bevat = 0x45;
        const ushort Antwoord = 0x06;
        const uint Toestaan = 0x7fff0000;
        const uint Weiger = 0x00050000 | 1; // EPERM
        const uint Onbekend = 0x00050000 | 38; // ENOSYS
        const uint Stop = 0x80000000;

        var filter = new List<Stapje>
        {
            new(Laad, 0, 0, 4),
            new(Gelijk, 1, 0, Arm ? 0xC00000B7 : 0xC000003E),
            new(Antwoord, 0, 0, Stop),
            new(Laad, 0, 0, 0),
        };

        void Verbied(uint nummer, uint antwoord = Weiger) => filter.AddRange([new(Gelijk, 0, 1, nummer), new(Antwoord, 0, 0, antwoord)]);

        if (!Arm)
        {
            // De tweede manier om op x86-64 aanroepen te doen (x32) heeft eigen nummers.
            filter.AddRange([new(Minstens, 0, 1, 0x40000000), new(Antwoord, 0, 0, Weiger)]);
        }

        foreach (var nummer in Verboden)
        {
            Verbied(nummer);
        }

        if (!programmas)
        {
            foreach (var nummer in Arm ? (uint[])[221, 281] : [57, 58, 59, 322]) // fork, vfork, execve, execveat
            {
                Verbied(nummer);
            }

            // Een thread mag, een nieuw proces niet. Van clone3 is dat niet te zien: "bestaat niet", dan neemt het
            // systeem clone, en daar staat het in de vlaggen (CLONE_THREAD).
            Verbied(435, Onbekend);
            filter.AddRange([new(Gelijk, 0, 4, Arm ? 220u : 56u), new(Laad, 0, 0, 16), new(Bevat, 1, 0, 0x10000), new(Antwoord, 0, 0, Weiger), new(Antwoord, 0, 0, Toestaan)]);

            // Een signaal alleen aan zichzelf (.NET pauzeert er zijn eigen threads mee), niet aan de app.
            var ik = (uint)Environment.ProcessId;
            foreach (var nummer in Arm ? (uint[])[129, 131] : [62, 234]) // kill, tgkill
            {
                filter.AddRange([new(Gelijk, 0, 4, nummer), new(Laad, 0, 0, 16), new(Gelijk, 1, 0, ik), new(Antwoord, 0, 0, Weiger), new(Antwoord, 0, 0, Toestaan)]);
            }

            Verbied(Arm ? 130u : 200u); // tkill
        }

        filter.Add(new(Antwoord, 0, 0, Toestaan));

        var stappen = filter.ToArray();
        fixed (Stapje* eerste = stappen)
        {
            var programma = new Filterprogramma { Lengte = (ushort)stappen.Length, Filter = eerste };

            // 1 = filter zetten; 1 = voor alle threads tegelijk (TSYNC), anders lukt het niet.
            return syscall(Arm ? 277 : 317, 1, 1, (nint)(&programma), 0, 0) == 0;
        }
    }

    private static uint[] Verboden => Arm
        ? [
            198, 199, 200, 201, 202, 203, 242, // socket, socketpair, bind, listen, accept, connect, accept4
            117, 270, 271, 272, 434, 438, 424, // ptrace, process_vm_readv/writev, kcmp, pidfd_open/getfd/send_signal
            425, 426, 427, 280, 241, 282, // io_uring, bpf, perf_event_open, userfaultfd
            39, 40, 41, 51, 97, 268, 428, 429, 430, 431, 432, 433, 442, // mount, chroot, unshare, setns, fsopen
            217, 218, 219, 264, 265, // sleutels, open_by_handle_at
            104, 105, 106, 273, 294, 142, 224, 225, 92, 89, 116, 170, 112, 266, 161, 162, // modules, kexec, herstart, klok, naam
            186, 189, 190, 193, 194, 196, 180, // berichten, semaforen en gedeeld geheugen van het systeem
            5, 6, 7, 14, 15, 16, 52, 53, 54, 55, 88, 452, 463, 466, // rechten, eigenaar, kenmerken en tijden van bestanden
        ]
        : [
            41, 42, 43, 49, 50, 53, 288,
            101, 310, 311, 312, 434, 438, 424,
            425, 426, 427, 321, 298, 323,
            165, 166, 155, 161, 272, 308, 428, 429, 430, 431, 432, 433, 442,
            248, 249, 250, 303, 304,
            175, 176, 246, 313, 320, 169, 167, 168, 135, 163, 103, 164, 227, 305, 170, 171, 154, 172, 173,
            68, 69, 70, 64, 65, 29, 30, 240,
            188, 189, 190, 197, 198, 199, 90, 91, 92, 93, 94, 132, 235, 260, 261, 268, 280, 452, 463, 466,
        ];

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Stapje(ushort Code, byte Waar, byte Onwaar, uint Waarde);

    [StructLayout(LayoutKind.Sequential)]
    private struct Filterprogramma
    {
        public ushort Lengte;
        public Stapje* Filter;
    }

    [LibraryImport("libc", SetLastError = true)]
    private static partial nint syscall(nint nummer, nint a, nint b, nint c, nint d, nint e);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int prctl(int wat, nint a, nint b, nint c, nint d);

    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int open(string pad, int vlaggen);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int close(int bestand);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int getrlimit(int soort, ulong* waarden);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int setrlimit(int soort, ulong* waarden);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int execve(byte* programma, byte** argumenten, byte** omgeving);
}
