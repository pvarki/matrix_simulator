namespace Twin.Sim.Units;

/// <summary>Where a member is in a rush of a bound under fire (backlog 0006 A4, BF1–BF2).</summary>
internal enum RushStage
{
    /// <summary>Not rushing.</summary>
    None,

    /// <summary>Getting up from prone.</summary>
    Up,

    /// <summary>Running to its rush place.</summary>
    Running,

    /// <summary>Going down prone at its rush place.</summary>
    Down,
}
