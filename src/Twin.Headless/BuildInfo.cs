using System.Reflection;
using Twin.Sim;

namespace Twin.Headless;

/// <summary>What the build recorded about the code (backlog 0022), for the <c>RunStarted</c> line of a log.</summary>
internal static class BuildInfo
{
    private static readonly string? InformationalVersion = InformationalVersionOf(typeof(BuildInfo).Assembly);

    /// <summary>
    /// The version number of the simulation engine (Twin.Sim): the part of its informational version before the commit
    /// (<c>1.0.0</c> in <c>1.0.0+&lt;commit&gt;</c>). The project sets no version yet, so it is the .NET default <c>1.0.0</c>.
    /// <c>unknown</c> without it.
    /// </summary>
    public static string EngineVersion { get; } = EngineVersionOf(InformationalVersionOf(typeof(Simulation).Assembly));

    /// <summary>
    /// The git commit this runner was built from, with <c>-dirty</c> if tracked files had uncommitted changes; set by the
    /// build in the informational version (<c>1.0.0+&lt;commit&gt;</c>, see Twin.Headless.csproj). <c>unknown</c> without it.
    /// </summary>
    public static string Commit { get; } = CommitOf(InformationalVersion);

    /// <summary>The run information a demo or runner logs: <paramref name="scenario"/>, the build's version and commit.</summary>
    public static RunInfo Run(string scenario = "") => new(scenario, Commit: Commit, EngineVersion: EngineVersion);

    private static string? InformationalVersionOf(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

    private static string EngineVersionOf(string? informationalVersion)
    {
        var version = informationalVersion?.Split('+', 2)[0];
        return string.IsNullOrEmpty(version) ? RunInfo.UnknownEngineVersion : version;
    }

    private static string CommitOf(string? informationalVersion)
    {
        var plus = informationalVersion?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        return plus >= 0 && plus < informationalVersion!.Length - 1 ? informationalVersion[(plus + 1)..] : RunInfo.UnknownCommit;
    }
}
