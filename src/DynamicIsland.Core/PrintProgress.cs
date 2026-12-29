namespace DynamicIsland.Core;

/// <summary>
/// Calcula o progresso das impressões. Em algumas impressoras, o "total de páginas" do Windows
/// diminui conforme elas saem; por isso vale o maior total já visto de cada documento.
/// </summary>
public sealed class PrintProgress
{
    private Dictionary<string, uint> _totals = [];

    /// <param name="jobs">Tudo que está na fila; o que não aparecer mais é esquecido.</param>
    /// <returns>De 0 a 1 por trabalho, ou nulo se a impressora não contar as páginas.</returns>
    public IReadOnlyDictionary<string, double?> Update(IEnumerable<(string Id, uint Printed, uint Total)> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);

        var totals = new Dictionary<string, uint>();
        var progress = new Dictionary<string, double?>();
        foreach (var (id, printed, total) in jobs)
        {
            var largest = Math.Max(total, _totals.GetValueOrDefault(id));
            totals[id] = largest;
            progress[id] = printed > 0 && largest > 0 ? Math.Min(1, (double)printed / largest) : null;
        }

        _totals = totals;
        return progress;
    }
}
