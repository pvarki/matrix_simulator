using System.Reflection;
using Twin.Sim;

namespace Twin.Headless;

/// <summary>What the build recorded about the code (backlog 0022), for the <c>RunStarted</c> line of a log.</summary>
internal static class BuildInfo
{
    /// <summary>
    /// The git commit this runner was built from, with <c>-dirty</c> if tracked files had uncommitted changes; set by the
    /// build in the informational version (<c>1.0.0+&lt;commit&gt;</c>, see Twin.Headless.csproj). <c>unknown</c> without it.
    /// </summary>
    public static string Commit { get; } = CommitOf(
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    private static string CommitOf(string? informationalVersion)
    {
        var plus = informationalVersion?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        return plus >= 0 && plus < informationalVersion!.Length - 1 ? informationalVersion[(plus + 1)..] : RunInfo.UnknownCommit;
    }
}
