using System.ComponentModel;
using System.Diagnostics;
using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>
/// Acompanha as impressões em uma thread própria. Parada, ela só espera o aviso do Windows;
/// com algo na fila, também relê a cada segundo, porque nem toda impressora avisa do progresso.
/// </summary>
internal sealed class PrintWatcher(Action<IReadOnlyCollection<JobReport>> report)
{
    private static readonly TimeSpan BusyInterval = TimeSpan.FromSeconds(1);

    // Uma impressão gera dezenas de avisos por segundo.
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan UnavailableAfter = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, List<PrintJob>> _byPrinter = [];
    private readonly Dictionary<string, long> _failingSince = [];
    private readonly PrintProgress _progress = new();
    private List<JobReport>? _lastReport;

    public void Start(CancellationToken cancellationToken) =>
        new Thread(() => Run(cancellationToken)) { IsBackground = true, Name = "Impressões" }.Start();

    private void Run(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                Watch(cancellationToken);
            }
            catch (Exception ex)
            {
                // Ex.: o serviço de impressão está desligado ou reiniciou.
                ErrorLog.WriteOnce(ex);
                cancellationToken.WaitHandle.WaitOne(RetryDelay);
            }
        }
    }

    private void Watch(CancellationToken cancellationToken)
    {
        using var server = PrintSpooler.OpenServer();
        using var changes = PrintSpooler.WatchJobs(server);
        WaitHandle[] signals = [cancellationToken.WaitHandle, changes];
        while (true)
        {
            var isBusy = ReadQueues();
            var readAt = Stopwatch.GetTimestamp();
            var signal = WaitHandle.WaitAny(signals, isBusy ? BusyInterval : Timeout.InfiniteTimeSpan);
            if (signal == 0)
            {
                return;
            }

            if (signal == 1)
            {
                PrintSpooler.Rearm(changes);
                var remaining = MinInterval - Stopwatch.GetElapsedTime(readAt);
                if (remaining > TimeSpan.Zero)
                {
                    cancellationToken.WaitHandle.WaitOne(remaining);
                }
            }
        }
    }

    // Um servidor de impressão que caiu não pode deixar "Imprimindo" na ilha para sempre.
    private void KeepLastReading(string printer)
    {
        if (_failingSince.TryAdd(printer, Stopwatch.GetTimestamp())
            || Stopwatch.GetElapsedTime(_failingSince[printer]) < UnavailableAfter
            || !_byPrinter.TryGetValue(printer, out var jobs))
        {
            return;
        }

        _byPrinter[printer] = [.. jobs.Select(job => job with
        {
            Report = job.Report with { State = JobState.NeedsAttention, Detail = "impressora indisponível" },
        })];
    }

    /// <returns>Há algo na fila?</returns>
    private bool ReadQueues()
    {
        var printers = PrintSpooler.ListPrinters();
        foreach (var removed in _byPrinter.Keys.Except(printers).ToList())
        {
            _byPrinter.Remove(removed);
            _failingSince.Remove(removed);
        }

        foreach (var printer in printers)
        {
            try
            {
                _byPrinter[printer] = PrintSpooler.ListJobs(printer);
                _failingSince.Remove(printer);
            }
            catch (Win32Exception ex)
            {
                // Mantém a última leitura: uma falha não pode parecer que tudo foi impresso.
                ErrorLog.WriteOnce(ex);
                KeepLastReading(printer);
            }
        }

        var jobs = _byPrinter.Values.SelectMany(items => items).ToList();
        var progress = _progress.Update(jobs.Select(job => (job.Report.Id, job.PagesPrinted, job.TotalPages)));
        List<JobReport> current = [.. jobs.Select(job => job.Report with { Progress = progress[job.Report.Id] })];
        if (_lastReport is null || !current.SequenceEqual(_lastReport))
        {
            _lastReport = current;
            report(current);
        }

        return current.Count > 0;
    }
}
