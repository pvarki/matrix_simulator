namespace Twin.Testing;

/// <summary>
/// A scenario run that several facts share and only read, run in named stages the first time a fact needs it. Declare it
/// as a <c>static readonly</c> field: <c>SharedRun.Start(...).Stage(...)</c> only lists the stages. A stage that throws,
/// such as a <see cref="ScenarioRun.RunUntil"/> that times out or a failed assertion, is recorded with its error and stops
/// the run: later stages are skipped. Each fact calls <see cref="Require(string)"/> with the last stage it needs, so a
/// failure fails only the facts that need that stage, each with a message naming it. When and how to share a run:
/// docs/testing.md, "Sharing a run".
/// </summary>
public sealed class SharedRun
{
    private readonly List<(string Name, Action Step)> _stages = [];
    private readonly Lazy<(int Failed, Exception? Error)> _outcome;
    private ScenarioRun? _sim;

    private SharedRun() => _outcome = new(RunAll);

    /// <summary>Lists a shared run whose first stage, <paramref name="stage"/>, builds it.</summary>
    public static SharedRun Start(string stage, Func<ScenarioRun> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var run = new SharedRun();
        run.Add(stage, () => run._sim = build());
        return run;
    }

    /// <summary>Lists <paramref name="step"/> as the next stage, <paramref name="stage"/>, run after the stages before it.</summary>
    public SharedRun Stage(string stage, Action<ScenarioRun> step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (_outcome.IsValueCreated)
        {
            throw new InvalidOperationException($"The shared run has already run; stage '{stage}' comes too late.");
        }

        Add(stage, () => step(_sim!));
        return this;
    }

    /// <summary>
    /// Runs the shared run if no fact has yet, and returns it once it reached <paramref name="stage"/> (and so every stage
    /// before it). Fails with a <see cref="ScenarioAssertionException"/> naming the stage and giving the error of the stage
    /// that failed otherwise. The first call runs every stage, so the run comes back as far as it got, not as it stood at
    /// <paramref name="stage"/>: read earlier moments from values a stage recorded.
    /// </summary>
    public ScenarioRun Require(string stage)
    {
        var index = _stages.FindIndex(s => s.Name == stage);
        if (index < 0)
        {
            throw new InvalidOperationException($"The shared run has no stage '{stage}'.");
        }

        var (failed, error) = _outcome.Value;
        if (index < failed)
        {
            return _sim!;
        }

        var where = index == failed ? "failed there" : $"stopped before it, at '{_stages[failed].Name}'";
        throw new ScenarioAssertionException($"needs '{stage}'; the shared run {where}: {error!.Message}", error);
    }

    /// <summary>Runs the shared run if no fact has yet, and returns it once it reached its last stage.</summary>
    public ScenarioRun Require() => Require(_stages[^1].Name);

    private void Add(string stage, Action step)
    {
        if (_stages.Exists(s => s.Name == stage))
        {
            throw new InvalidOperationException($"The shared run already has a stage '{stage}'.");
        }

        _stages.Add((stage, step));
    }

    // Any error of a stage is recorded, not only timeouts: it is rethrown, as the inner exception, to each fact that needs
    // the stage, and no fact that needs only earlier stages should fail on it.
    private (int Failed, Exception? Error) RunAll()
    {
        for (var i = 0; i < _stages.Count; i++)
        {
            try
            {
                _stages[i].Step();
            }
            catch (Exception e)
            {
                return (i, e);
            }
        }

        return (_stages.Count, null);
    }
}
