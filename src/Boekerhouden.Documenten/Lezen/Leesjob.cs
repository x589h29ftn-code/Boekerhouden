using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Boekerhouden.Documenten;

/// <summary>
/// Windows: het leesproces in een "job" met een geheugengrens, zonder toestemming om andere programma's te starten en
/// zonder toegang tot het klembord en andere vensters. Stopt de app (ook na een crash), dan stopt Windows het leesproces.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class Leesjob : IDisposable
{
    private const int UitgebreideGrenzen = 9;
    private const int Schermgrenzen = 4;

    private const uint ActieveProcessen = 0x8;
    private const uint Procesgeheugen = 0x100;
    private const uint StilBijFout = 0x400;
    private const uint StopMetApp = 0x2000;

    private readonly SafeFileHandle job;
    private readonly uint processen;

    /// <param name="processen">Hoeveel processen er in de job mogen: 1, of meer als de tekstherkenning een los programma is.</param>
    internal Leesjob(Process proces, uint processen, long geheugen)
    {
        this.processen = processen;
        job = CreateJobObjectW(0, null);
        if (job.IsInvalid)
        {
            throw new Win32Exception();
        }

        Begrens(geheugen);

        // Klembord lezen en schrijven, vensters van andere programma's, systeeminstellingen, bureaublad en afmelden.
        uint scherm = 0xFF;
        if (!SetInformationJobObject(job, Schermgrenzen, ref scherm, sizeof(uint)) || !AssignProcessToJobObject(job, proces.Handle))
        {
            var fout = new Win32Exception();
            job.Dispose();
            throw fout;
        }
    }

    internal void Begrens(long geheugen)
    {
        var grenzen = new Grenzen { Vlaggen = ActieveProcessen | Procesgeheugen | StilBijFout | StopMetApp, Processen = processen, Procesgeheugen = (nuint)geheugen };
        if (!SetInformationJobObject(job, UitgebreideGrenzen, ref grenzen, (uint)Marshal.SizeOf<Grenzen>()))
        {
            throw new Win32Exception();
        }
    }

    public void Dispose() => job.Dispose();

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Grenzen
    {
        public long ProcesTijd;
        public long JobTijd;
        public uint Vlaggen;
        public nuint MinimaalWerkgeheugen;
        public nuint MaximaalWerkgeheugen;
        public uint Processen;
        public nuint Kernen;
        public uint Prioriteit;
        public uint Planning;
        public ulong Lezen;
        public ulong Schrijven;
        public ulong Overig;
        public ulong GelezenBytes;
        public ulong GeschrevenBytes;
        public ulong OverigeBytes;
        public nuint Procesgeheugen;
        public nuint Jobgeheugen;
        public nuint PiekProces;
        public nuint PiekJob;
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateJobObjectW(nint beveiliging, string? naam);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(SafeFileHandle job, int soort, ref Grenzen gegevens, uint lengte);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(SafeFileHandle job, int soort, ref uint gegevens, uint lengte);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(SafeFileHandle job, nint proces);
}
