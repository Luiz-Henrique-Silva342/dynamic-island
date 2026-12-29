using System.Collections.Immutable;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows.Threading;
using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>Junta downloads, comandos e impressões. Use sempre na thread da interface.</summary>
internal sealed class JobService(Dispatcher dispatcher)
{
    private readonly JobBoard _board = new();
    private readonly Dictionary<int, JobTracker> _downloads = [];
    private readonly JobTracker _prints = new(JobKind.Print, vanishedMeansDone: true);
    private int _lastCommand;

    public event Action<ImmutableList<Job>>? Changed;
    public event Action<JobKind, IslandNotice>? Noticed;

    public Task RunAsync(CancellationToken cancellationToken)
    {
        new PrintWatcher(reports => dispatcher.BeginInvoke(() => UpdatePrints(reports))).Start(cancellationToken);
        return PipeListener.RunAsync(CommandProtocol.PipeName, PipeDirection.In, ServeCommandAsync, cancellationToken);
    }

    /// <param name="downloads">Nulo quando o navegador desconecta.</param>
    public void UpdateDownloads(int connection, ImmutableList<JobReport>? downloads)
    {
        var source = $"download:{connection}";
        if (downloads is null)
        {
            _downloads.Remove(connection);
            Forget(source);
            return;
        }

        if (!_downloads.TryGetValue(connection, out var tracker))
        {
            tracker = _downloads[connection] = new JobTracker(JobKind.Download, vanishedMeansDone: false);
        }

        Show(source, tracker.Update(downloads, DateTimeOffset.UtcNow), job =>
            job.State == JobState.Succeeded ? $"{connection}:{job.Id}" : "");
    }

    private void UpdatePrints(IReadOnlyCollection<JobReport> reports) =>
        Show("print", _prints.Update(reports, DateTimeOffset.UtcNow), _ => "");

    private void Show(string source, JobChanges changes, Func<Job, string> downloadIdFor)
    {
        _board.Set(source, changes.Active);
        Changed?.Invoke(_board.All());
        foreach (var result in changes.Results)
        {
            Notice(result, downloadIdFor(result.Job));
        }
    }

    private void Forget(string source)
    {
        _board.Remove(source);
        Changed?.Invoke(_board.All());
    }

    private void Notice(JobResult result, string downloadId = "") => Noticed?.Invoke(result.Job.Kind, new IslandNotice(
        result.Job.Name,
        JobText.Outcome(result),
        result.Job.State == JobState.Succeeded ? Glyphs.For(result.Job.Kind) : Glyphs.Warning,
        DownloadId: downloadId,
        IsKept: true));

    private async Task ServeCommandAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        var source = $"command:{++_lastCommand}";
        Job? job = null;
        CommandMessage? end = null;
        try
        {
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            while (end is null && await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                var message = CommandMessage.Parse(line);
                if (message is { IsFinished: true })
                {
                    end = message;
                }
                else if (job is null && message is { Name: { Length: > 0 } name })
                {
                    job = new Job(
                        source, JobKind.Command, name, JobState.Running, Progress: null, Detail: "", Place: "",
                        DateTimeOffset.UtcNow);
                    _board.Set(source, [job]);
                    Changed?.Invoke(_board.All());
                }
            }
        }
        catch (OperationCanceledException)
        {
            // A ilha está fechando.
        }
        catch (Exception ex)
        {
            ErrorLog.WriteOnce(ex);
        }
        finally
        {
            await pipe.DisposeAsync();
        }

        if (job is null || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        Forget(source);

        // Sem código de saída, a pessoa interrompeu o comando ou fechou o terminal.
        if (end is { ExitCode: { } exitCode })
        {
            var state = exitCode == 0 ? JobState.Succeeded : JobState.Failed;
            Notice(new JobResult(job with { State = state }, DateTimeOffset.UtcNow, exitCode));
        }
    }
}
