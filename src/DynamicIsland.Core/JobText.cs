using System.Globalization;

namespace DynamicIsland.Core;

/// <summary>Os textos que descrevem um trabalho na ilha.</summary>
public static class JobText
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>O texto curto à direita do nome.</summary>
    public static string Status(Job job, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);
        return job switch
        {
            { State: JobState.Paused } => "Pausado",
            { State: JobState.NeedsAttention } => job.Detail,
            { Kind: JobKind.Command } => Elapsed(now - job.StartedAt),
            { Progress: { } progress } => $"{Math.Floor(progress * 100)}%",
            { Kind: JobKind.Print } => "Imprimindo",
            _ => job.Detail,
        };
    }

    /// <summary>O texto do aviso quando o trabalho termina ou para.</summary>
    public static string Outcome(JobResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var job = result.Job;
        return (job.Kind, job.State) switch
        {
            (_, JobState.NeedsAttention) => $"{job.Place}: {job.Detail}",
            (JobKind.Download, JobState.Succeeded) => "Download concluído",
            (JobKind.Download, _) => "O download falhou",
            (JobKind.Command, JobState.Succeeded) => $"Terminou em {Elapsed(result.At - job.StartedAt)}",
            (JobKind.Command, _) => $"Falhou com o código {result.ExitCode} após {Elapsed(result.At - job.StartedAt)}",

            // O Windows sabe que o documento saiu da fila, não que o papel saiu da impressora.
            (JobKind.Print, JobState.Succeeded) => $"Saiu da fila de {job.Place}",
            _ => $"A impressão em {job.Place} falhou",
        };
    }

    public static string Elapsed(TimeSpan time)
    {
        var seconds = Math.Max(0, (long)time.TotalSeconds);
        return seconds < 3600
            ? $"{seconds / 60}:{seconds % 60:00}"
            : $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(Portuguese, $"{bytes / (double)(1L << 30):0.0} GB"),
        >= 1L << 20 => string.Create(Portuguese, $"{bytes / (double)(1L << 20):0} MB"),
        _ => string.Create(Portuguese, $"{Math.Max(0, bytes) / 1024.0:0} KB"),
    };
}
