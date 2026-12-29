using System.Collections.Immutable;

namespace DynamicIsland.Core;

public enum JobKind
{
    Download,
    Command,
    Print,
}

public enum JobState
{
    Running,
    Paused,

    /// <summary>Parado até a pessoa resolver algo, como falta de papel.</summary>
    NeedsAttention,
    Succeeded,
    Failed,
    Canceled,
}

/// <summary>Um trabalho em andamento.</summary>
/// <param name="Progress">De 0 a 1, ou nulo quando não dá para saber.</param>
/// <param name="Detail">O que mostrar ao lado do nome: tamanho baixado ou motivo da parada.</param>
/// <param name="Place">Onde acontece, como o nome da impressora.</param>
public sealed record Job(
    string Id,
    JobKind Kind,
    string Name,
    JobState State,
    double? Progress,
    string Detail,
    string Place,
    DateTimeOffset StartedAt);

/// <summary>Algo que merece um aviso: o trabalho terminou, falhou ou precisa de atenção.</summary>
public sealed record JobResult(Job Job, DateTimeOffset At, int? ExitCode = null);

/// <summary>A situação de um trabalho, como a origem (navegador ou fila de impressão) a descreve.</summary>
public sealed record JobReport(
    string Id, string Name, JobState State, double? Progress = null, string Detail = "", string Place = "");

public sealed record JobChanges(ImmutableList<Job> Active, ImmutableList<JobResult> Results);

/// <summary>
/// Compara listas completas e sucessivas da mesma origem para descobrir o que começou e o que terminou.
/// </summary>
/// <param name="vanishedMeansDone">
/// A fila de impressão apaga o que terminou. Já um download que some só foi tirado da lista.
/// </param>
public sealed class JobTracker(JobKind kind, bool vanishedMeansDone)
{
    private ImmutableDictionary<string, Job> _active = ImmutableDictionary<string, Job>.Empty;
    private ImmutableHashSet<string> _finished = [];
    private bool _hasBaseline;

    public JobChanges Update(IReadOnlyCollection<JobReport> reports, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reports);

        var active = ImmutableDictionary.CreateBuilder<string, Job>();
        var finished = ImmutableHashSet.CreateBuilder<string>();
        var results = ImmutableList.CreateBuilder<JobResult>();
        foreach (var report in reports)
        {
            var previous = _active.GetValueOrDefault(report.Id);
            var job = new Job(
                report.Id, kind, report.Name, report.State, report.Progress, report.Detail, report.Place,
                previous?.StartedAt ?? now);

            if (report.State is JobState.Running or JobState.Paused or JobState.NeedsAttention)
            {
                active[job.Id] = job;
                if (job.State == JobState.NeedsAttention && previous?.State != JobState.NeedsAttention)
                {
                    results.Add(new JobResult(job, now));
                }

                continue;
            }

            // O que já estava terminado quando a ilha abriu não é novidade.
            var isNew = _hasBaseline && !_finished.Contains(job.Id);
            finished.Add(job.Id);
            if (isNew && job.State != JobState.Canceled)
            {
                results.Add(new JobResult(job, now));
            }
        }

        if (vanishedMeansDone)
        {
            // Um trabalho parado que some foi cancelado, não concluído.
            results.AddRange(_active.Values
                .Where(job => job.State == JobState.Running && !active.ContainsKey(job.Id) && !finished.Contains(job.Id))
                .Select(job => new JobResult(job with { State = JobState.Succeeded }, now)));
        }

        _active = active.ToImmutable();
        _finished = finished.ToImmutable();
        _hasBaseline = true;
        return new JobChanges([.. _active.Values], results.ToImmutable());
    }
}

/// <summary>Junta os trabalhos de todas as origens, os mais recentes primeiro.</summary>
public sealed class JobBoard
{
    private readonly Dictionary<string, ImmutableList<Job>> _bySource = [];

    public void Set(string source, ImmutableList<Job> jobs) => _bySource[source] = jobs;

    public void Remove(string source) => _bySource.Remove(source);

    public ImmutableList<Job> All() =>
        [.. _bySource.Values
            .SelectMany(jobs => jobs)
            .OrderByDescending(job => job.StartedAt)
            .ThenBy(job => job.Id, StringComparer.Ordinal)];
}
