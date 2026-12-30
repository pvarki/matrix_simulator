namespace Twin.Sim.Belief;

/// <summary>
/// What a report of an enemy rests on (backlog 0015 B4.13; Hugo, 2026-12-19). A sighting beats a guess from fire: a
/// guess is set anew at every shot, so by its time alone it would always be the newest news.
/// </summary>
internal enum ReportKind
{
    /// <summary>Somebody saw the enemy: the first speaker's contact was observed or last seen.</summary>
    Sighting,

    /// <summary>Somebody guessed where the enemy is from the fire it received.</summary>
    Guess,
}
