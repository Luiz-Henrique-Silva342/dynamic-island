namespace DynamicIsland.Core;

/// <summary>
/// Um valor puxado por uma mola. Guarda a velocidade: se o destino muda no meio do caminho,
/// o movimento continua em vez de recomeçar.
/// </summary>
public readonly record struct Spring(double Value, double Velocity = 0)
{
    private const double MaxStep = 1.0 / 240;

    /// <param name="stiffness">Rapidez, em radianos por segundo.</param>
    /// <param name="damping">1 chega sem passar do destino; menos que isso, passa um pouco e volta.</param>
    public Spring Step(double target, TimeSpan elapsed, double stiffness, double damping)
    {
        // Passos curtos, para o movimento ser o mesmo a 60 ou a 144 quadros por segundo.
        var steps = (int)Math.Ceiling(elapsed.TotalSeconds / MaxStep);
        var step = elapsed.TotalSeconds / Math.Max(1, steps);
        var (value, velocity) = this;
        for (var i = 0; i < steps; i++)
        {
            velocity += ((stiffness * stiffness * (target - value)) - (2 * damping * stiffness * velocity)) * step;
            value += velocity * step;
        }

        return new Spring(value, velocity);
    }

    /// <summary>Tão perto e tão devagar que não dá mais para ver o movimento.</summary>
    public bool IsSettledAt(double target) => Math.Abs(target - Value) < 0.1 && Math.Abs(Velocity) < 2;
}
