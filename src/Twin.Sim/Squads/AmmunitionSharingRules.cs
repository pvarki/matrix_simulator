namespace Twin.Sim.Squads;

/// <summary>
/// How squad members share ammunition (backlog 0029, AM4 to AM6). In a lull a member short of rounds takes those of a fallen
/// squad mate beside it, or gets some from a living one, between weapons of one class only.
/// </summary>
/// <param name="ShortShare">A member with less than this share of its full load is short of rounds, and nobody gives away
/// rounds below its own such share. **[PROPOSAL]**</param>
/// <param name="BesideMeters">A squad mate this near is beside the member. **[PROPOSAL]**</param>
/// <param name="LullSeconds">A member that has neither fired nor come under fire for this long is in a lull.
/// **[PROPOSAL]**</param>
public sealed record AmmunitionSharingRules(double ShortShare = 0.2, double BesideMeters = 10, double LullSeconds = 30)
{
    /// <summary>The starting values of backlog 0029.</summary>
    public static AmmunitionSharingRules Default { get; } = new();
}
