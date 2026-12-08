namespace Twin.Sim;

/// <summary>
/// What the caller knows about a run and the simulation cannot find out itself (backlog 0022): logged in
/// <see cref="Events.RunStarted"/>. The simulation never reads git or files for these. Not part of the state hash.
/// </summary>
/// <param name="Scenario">The scenario id, for example <c>st1-ambush</c>; empty for a simulation built in code.</param>
/// <param name="Variant">The run variant, for example the leader's answer <c>Grant</c>; empty if none.</param>
/// <param name="Commit">The git commit of the code, with <c>-dirty</c> for uncommitted changes; <c>unknown</c> if not known.</param>
public sealed record RunInfo(string Scenario = "", string Variant = "", string Commit = RunInfo.UnknownCommit)
{
    /// <summary>The commit logged when the caller does not know it.</summary>
    public const string UnknownCommit = "unknown";

    /// <summary>No run information: empty scenario and variant, unknown commit.</summary>
    public static RunInfo None { get; } = new();
}
