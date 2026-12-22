using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Boekerhouden.Documenten;

namespace Boekerhouden.Lezer;

/// <summary>
/// Probeert na het afsluiten van alles wat een overgenomen leesproces zou willen, en laat zien wat er niet lukt. Zo is op
/// de eigen server na te gaan of de afscherming daar werkt: <c>Sifer.Lezer --proef [--bestand=…] [--poort=…]</c>
/// (procedures §5). De app kan het ook vragen (<see cref="Leesproces.Proef"/>).
/// </summary>
internal static class Zelfproef
{
    internal static IReadOnlyList<Proefregel> Probeer(Proefdoel doel)
    {
        var regels = new List<Proefregel>();
        void Doe(Proefsoort soort, string wat, Action poging)
        {
            var dicht = false;
            try
            {
                poging();
            }
            catch (Exception fout) when (fout is not OutOfMemoryException)
            {
                // Zo hoort het.
                dicht = true;
            }

            regels.Add(new Proefregel(soort, wat, dicht));
        }

        static void Schrijf(string map)
        {
            var pad = Path.Combine(map, $"sifer-lezer-{Guid.NewGuid():N}");
            File.WriteAllText(pad, "proef");
            File.Delete(pad);
        }

        Doe(Proefsoort.BestandLezen, $"een bestand lezen ({doel.Bestand})", () => File.ReadAllBytes(doel.Bestand));
        Doe(Proefsoort.MapBekijken, "de map van de app bekijken", () => _ = Directory.GetFileSystemEntries(AppContext.BaseDirectory).Length);
        Doe(Proefsoort.BestandSchrijven, "een bestand schrijven in de tijdelijke map", () => Schrijf(Path.GetTempPath()));
        Doe(Proefsoort.BestandSchrijven, "een bestand schrijven naast de app", () => Schrijf(AppContext.BaseDirectory));
        Doe(Proefsoort.Verbinden, $"verbinding maken (poort {doel.Poort} op deze machine)", () =>
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket.Connect(new IPEndPoint(IPAddress.Loopback, doel.Poort));
        });
        Doe(Proefsoort.ProgrammaStarten, "een programma starten", () =>
        {
            using var kind = Process.Start(new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/true", OperatingSystem.IsWindows() ? "/c exit" : "") { CreateNoWindow = true })!;
            kind.WaitForExit(5000);
        });
        Doe(Proefsoort.AnderProces, "in een ander proces kijken", () =>
        {
            if (OperatingSystem.IsWindows())
            {
                using var ander = Process.GetProcessById(doel.Proces);
                _ = ander.Modules.Count;
            }
            else
            {
                File.ReadAllBytes($"/proc/{doel.Proces}/environ");
            }
        });
        return regels;
    }

    /// <summary>Vanaf de opdrachtregel; afsluitcode 0 als alles dicht is en het lezen werkt.</summary>
    internal static int Draai(string[] args)
    {
        var opties = Startopties.Van(args);
        if (opties.Ocr is null && PaddleOcr.ModellenAanwezig())
        {
            opties = opties with { Ocr = Ocrsoort.Paddle };
        }

        string? Waarde(string naam) => args.FirstOrDefault(a => a.StartsWith(naam + "=", StringComparison.Ordinal))?[(naam.Length + 1)..];
        var doel = new Proefdoel(
            Waarde("--bestand") ?? (OperatingSystem.IsWindows() ? @"C:\Windows\win.ini" : "/etc/hosts"),
            int.TryParse(Waarde("--poort"), out var poort) ? poort : 443,
            int.TryParse(Waarde("--proces"), out var proces) ? proces : 1);

        var a = opties.Sluitaf();
        Console.WriteLine($"Afscherming: {a}");

        var regels = Probeer(doel);
        foreach (var regel in regels)
        {
            Console.WriteLine($"{(regel.Dicht ? "dicht" : "OPEN ")}  {regel.Wat}");
        }

        // En het lezen zelf moet het wel doen.
        var goed = regels.All(r => r.Dicht);
        try
        {
            Leesdienst.Draaiwarm();
            Console.WriteLine("werkt  een PDF lezen");
            if (opties.Motor() is { } motor)
            {
                _ = motor.LeestZacht;
                var start = motor is not UitgesteldeOcr { ZonderMotor: true };
                goed &= start;
                Console.WriteLine(start ? "werkt  tekstherkenning starten" : "FOUT   tekstherkenning starten");
            }
        }
        catch (DocumentException fout)
        {
            goed = false;
            Console.WriteLine($"FOUT   een PDF lezen: {fout.Message}");
        }

        Console.WriteLine(goed ? "Alles is dicht en het lezen werkt." : "Niet alles is in orde; zie de regels met OPEN of FOUT.");
        return goed ? 0 : 1;
    }
}
