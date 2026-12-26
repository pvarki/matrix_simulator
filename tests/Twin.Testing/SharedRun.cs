namespace Twin.Testing;

/// <summary>
/// A scenario run that several facts share and only read (a <c>static readonly Lazy</c>), run in named stages. A stage
/// that throws, such as a <see cref="ScenarioRun.RunUntil"/> that times out or a failed assertion, is recorded with its
/// error and stops the run: later stages are skipped. Each fact first calls <see cref="Require"/> with the last stage it
/// needs, so a failure fails only the facts that need that stage, each with a message naming it; a fact that needs only
/// stages before it runs as normal.
/// </summary>
public sealed class SharedRun
{
    private readonly List<string> _reached = [];
    private readonly List<string> _skipped = [];
    private ScenarioRun? _sim;
    private (string Stage, Exception Error)? _failure;

    private SharedRun()
    {
    }

    /// <summary>Starts a shared run whose first stage, <paramref name="stage"/>, builds it.</summary>
    public static SharedRun Start(string stage, Func<ScenarioRun> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var run = new SharedRun();
        return run.Run(stage, () => run._sim = build());
    }

    /// <summary>The run. Call <see cref="Require"/> first.</summary>
    public ScenarioRun Sim => _sim ?? throw new InvalidOperationException("The shared run was not built; call Require first.");

    /// <summary>Runs <paramref name="step"/> as the stage <paramref name="stage"/>, unless an earlier stage failed.</summary>
    public SharedRun Stage(string stage, Action<ScenarioRun> step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return Run(stage, () => step(Sim));
    }

    /// <summary>
    /// Fails with a <see cref="ScenarioAssertionException"/> unless the shared run reached <paramref name="stage"/> (and so
    /// every stage before it). The message names the stage and gives the error of the stage that failed.
    /// </summary>
    public void Require(string stage)
    {
        if (_reached.Contains(stage))
        {
            return;
        }

        if (_failure is { } failure && (failure.Stage == stage || _skipped.Contains(stage)))
        {
            var where = failure.Stage == stage ? "failed there" : $"stopped before it, at '{failure.Stage}'";
            throw new ScenarioAssertionException($"needs '{stage}'; the shared run {where}: {failure.Error.Message}", failure.Error);
        }

        throw new InvalidOperationException($"The shared run has no stage '{stage}'.");
    }

    // Any error of a stage is recorded, not only timeouts: it is rethrown, as the inner exception, to each fact that needs
    // the stage, and no fact that needs only earlier stages should fail on it.
    private SharedRun Run(string stage, Action step)
    {
        if (_failure is not null)
        {
            _skipped.Add(stage);
            return this;
        }

        try
        {
            step();
            _reached.Add(stage);
        }
        catch (Exception e)
        {
            _failure = (stage, e);
        }

        return this;
    }
}
