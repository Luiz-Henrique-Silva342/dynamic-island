using System.ComponentModel;
using System.Runtime.InteropServices;
using DynamicIsland.Core;
using Microsoft.Win32.SafeHandles;

namespace DynamicIsland.App;

/// <param name="Report">Ainda sem o progresso, que depende das leituras anteriores.</param>
internal sealed record PrintJob(JobReport Report, uint PagesPrinted, uint TotalPages);

/// <summary>Acesso à fila de impressão do Windows. As chamadas podem demorar com impressoras de rede.</summary>
internal static unsafe partial class PrintSpooler
{
    private const uint EnumLocal = 0x2;
    private const uint EnumConnections = 0x4;
    private const uint ChangeJob = 0x0000FF00;
    private const int ErrorInsufficientBuffer = 122;
    private const uint MaxJobsPerPrinter = 100;

    public static List<string> ListPrinters()
    {
        // O nível 4 lê só o registro local, sem esperar por impressoras de rede desligadas.
        const uint Level = 4;
        return Read(
            (byte* buffer, uint size, out uint needed, out uint count) =>
                EnumPrinters(EnumLocal | EnumConnections, null, Level, buffer, size, out needed, out count),
            (PrinterInfo4* printer) => new string(printer->PrinterName));
    }

    /// <summary>Os trabalhos que este usuário enviou para a impressora.</summary>
    public static List<PrintJob> ListJobs(string printer)
    {
        using var handle = Open(printer);
        var jobs = Read(
            (byte* buffer, uint size, out uint needed, out uint count) =>
                EnumJobs(handle, 0, MaxJobsPerPrinter, 1, buffer, size, out needed, out count),
            (JobInfo1* job) => (User: new string(job->UserName), Job: Describe(printer, job)));
        return [.. jobs
            .Where(job => string.Equals(job.User, Environment.UserName, StringComparison.OrdinalIgnoreCase))
            .Select(job => job.Job)];
    }

    /// <summary>Abre o servidor de impressão deste PC, que avisa sobre todas as impressoras.</summary>
    public static SafePrinterHandle OpenServer() => Open(null);

    public static PrintChangeWaitHandle WatchJobs(SafePrinterHandle server)
    {
        var handle = FindFirstPrinterChangeNotification(server, ChangeJob, 0, 0);
        return handle.IsInvalid ? throw new Win32Exception() : new PrintChangeWaitHandle(handle);
    }

    /// <summary>Volta a escutar depois de um aviso.</summary>
    public static void Rearm(PrintChangeWaitHandle changes)
    {
        if (!FindNextPrinterChangeNotification(changes.SafeWaitHandle, out _, 0, 0))
        {
            throw new Win32Exception();
        }
    }

    private static PrintJob Describe(string printer, JobInfo1* job)
    {
        var (state, reason) = PrintJobStatus.Describe((PrintJobFlags)job->Status);
        var name = new string(job->Document);
        var report = new JobReport(
            $"{printer}:{job->JobId}", name.Length > 0 ? name : "Documento", state, Detail: reason, Place: printer);
        return new PrintJob(report, job->PagesPrinted, job->TotalPages);
    }

    private static SafePrinterHandle Open(string? printer) =>
        OpenPrinter(printer, out var handle, 0) ? handle : throw new Win32Exception();

    private delegate bool Enumerate(byte* buffer, uint size, out uint needed, out uint count);

    private delegate TResult Convert<TItem, TResult>(TItem* item) where TItem : unmanaged;

    // O Windows diz de quanto espaço precisa; a lista pode crescer entre uma chamada e outra.
    private static List<TResult> Read<TItem, TResult>(Enumerate enumerate, Convert<TItem, TResult> convert)
        where TItem : unmanaged
    {
        var size = 0u;
        while (true)
        {
            var buffer = (byte*)NativeMemory.Alloc(Math.Max(size, 1));
            try
            {
                if (enumerate(buffer, size, out var needed, out var count))
                {
                    var results = new List<TResult>((int)count);
                    for (var i = 0; i < count; i++)
                    {
                        results.Add(convert((TItem*)buffer + i));
                    }

                    return results;
                }

                var error = Marshal.GetLastPInvokeError();
                if (error != ErrorInsufficientBuffer || needed <= size)
                {
                    throw new Win32Exception(error);
                }

                size = needed;
            }
            finally
            {
                NativeMemory.Free(buffer);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PrinterInfo4
    {
        public char* PrinterName;
        public char* ServerName;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobInfo1
    {
        public uint JobId;
        public char* PrinterName;
        public char* MachineName;
        public char* UserName;
        public char* Document;
        public char* DataType;
        public char* StatusText;
        public uint Status;
        public uint Priority;
        public uint Position;
        public uint TotalPages;
        public uint PagesPrinted;
        public fixed ushort Submitted[8];
    }

    [LibraryImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenPrinter(string? name, out SafePrinterHandle printer, nint defaults);

    [LibraryImport("winspool.drv")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ClosePrinter(nint printer);

    [LibraryImport("winspool.drv", EntryPoint = "EnumPrintersW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumPrinters(
        uint flags, string? name, uint level, byte* buffer, uint size, out uint needed, out uint count);

    [LibraryImport("winspool.drv", EntryPoint = "EnumJobsW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumJobs(
        SafePrinterHandle printer, uint first, uint limit, uint level, byte* buffer, uint size, out uint needed, out uint count);

    [LibraryImport("winspool.drv", SetLastError = true)]
    private static partial SafePrintChangeHandle FindFirstPrinterChangeNotification(
        SafePrinterHandle printer, uint filter, uint options, nint notifyOptions);

    [LibraryImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FindNextPrinterChangeNotification(
        SafeWaitHandle change, out uint reason, nint notifyOptions, nint info);

    [LibraryImport("winspool.drv")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FindClosePrinterChangeNotification(nint change);
}

internal sealed class SafePrinterHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
{
    protected override bool ReleaseHandle() => PrintSpooler.ClosePrinter(handle);
}

internal sealed class SafePrintChangeHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
{
    protected override bool ReleaseHandle() => PrintSpooler.FindClosePrinterChangeNotification(handle);
}

/// <summary>Permite esperar pelo aviso da fila junto com outros sinais.</summary>
internal sealed class PrintChangeWaitHandle : WaitHandle
{
    private readonly SafePrintChangeHandle _change;

    public PrintChangeWaitHandle(SafePrintChangeHandle change)
    {
        _change = change;

        // Quem fecha este handle é a fila de impressão, não o CloseHandle.
        SafeWaitHandle = new SafeWaitHandle(change.DangerousGetHandle(), ownsHandle: false);
    }

    protected override void Dispose(bool explicitDisposing)
    {
        base.Dispose(explicitDisposing);
        if (explicitDisposing)
        {
            _change.Dispose();
        }
    }
}
