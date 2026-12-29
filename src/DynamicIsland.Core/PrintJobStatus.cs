namespace DynamicIsland.Core;

/// <summary>Os estados JOB_STATUS_* da fila de impressão do Windows.</summary>
[Flags]
public enum PrintJobFlags
{
    None = 0,
    Paused = 0x1,
    Error = 0x2,
    Deleting = 0x4,
    Spooling = 0x8,
    Printing = 0x10,
    Offline = 0x20,
    PaperOut = 0x40,
    Printed = 0x80,
    Deleted = 0x100,
    BlockedQueue = 0x200,
    UserIntervention = 0x400,
    Restart = 0x800,
    Complete = 0x1000,
    Retained = 0x2000,
}

public static class PrintJobStatus
{
    /// <returns>O estado e, se a impressão parou, o motivo.</returns>
    public static (JobState State, string Reason) Describe(PrintJobFlags flags) => flags switch
    {
        // Terminado e cancelado vêm antes: a fila mantém os estados anteriores ligados.
        // Retained não conta como terminado, porque aparece já durante a impressão.
        _ when Has(flags, PrintJobFlags.Printed | PrintJobFlags.Complete)
            => (JobState.Succeeded, ""),
        _ when Has(flags, PrintJobFlags.Deleting | PrintJobFlags.Deleted) => (JobState.Canceled, ""),
        _ when Has(flags, PrintJobFlags.PaperOut) => (JobState.NeedsAttention, "sem papel"),
        _ when Has(flags, PrintJobFlags.Offline) => (JobState.NeedsAttention, "impressora offline"),
        _ when Has(flags, PrintJobFlags.Error | PrintJobFlags.BlockedQueue | PrintJobFlags.UserIntervention)
            => (JobState.NeedsAttention, "verifique a impressora"),
        _ when Has(flags, PrintJobFlags.Paused) => (JobState.Paused, ""),
        _ => (JobState.Running, ""),
    };

    private static bool Has(PrintJobFlags flags, PrintJobFlags any) => (flags & any) != 0;
}
