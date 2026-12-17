namespace Twin.Sim.Orders;

/// <summary>
/// Why an order was rejected when it was issued (ADR 0020). These are invalid orders: a unit never turns an order down
/// of its own will. One reason per kind of check in the order validator.
/// </summary>
public enum OrderRejectionReason
{
    /// <summary>The order type may not be issued: an internal command, or an order from another assembly.</summary>
    NotIssuable,

    /// <summary>There is no unit with the given id.</summary>
    UnknownUnit,

    /// <summary>The unit is out of action.</summary>
    OutOfAction,

    /// <summary>The order needs a fighter, and the unit does not fight.</summary>
    NotAFighter,

    /// <summary>A squad order went to a unit that does not lead a squad.</summary>
    NotASquadLeader,

    /// <summary>The unit is not a squad member who could rejoin its squad.</summary>
    NotASquadMember,

    /// <summary>
    /// A value in the order is invalid: an unknown enum value, a direction, size or distance that is not usable. Also the
    /// position search's limits on a defence area's size and distance, which are cost guards, not military reasons.
    /// </summary>
    InvalidValue,

    /// <summary>A point or area of the order lies outside the map.</summary>
    OffTheMap,

    /// <summary>The order needs a movement profile, and the unit has none.</summary>
    NoMovementProfile,

    /// <summary>The order needs a raster world with terrain classes.</summary>
    NeedsRasterWorld,

    /// <summary>The unit starts, or would end, beyond the corridor's outer limit.</summary>
    OutsideCorridor,

    /// <summary>The unit starts, or would end, on terrain it cannot cross.</summary>
    ImpassableTerrain,

    /// <summary>The fire target is unknown, not a fighter, or on the shooter's own side.</summary>
    InvalidTarget,
}
