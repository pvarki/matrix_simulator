using Twin.Sim.Radio;

namespace Twin.Testing;

/// <summary>
/// The starting values of backlog 0027 task 1, the platoon's radio net: how long each kind of message is on the air.
/// Doctrine values marked [PROPOSAL] in the backlog until studied. Tests compute their expectations from these, so
/// calibrating the simulation's defaults later changes only this file.
/// </summary>
public static class SpecRadio
{
    /// <summary>The net most tests put their radios on.</summary>
    public const string PlatoonNet = "p1";

    /// <summary>Time on the air of a short advance report (ennakkoilmoitus): 5 s [PROPOSAL].</summary>
    public static readonly TimeSpan AdvanceReport = TimeSpan.FromSeconds(5);

    /// <summary>Time on the air of an order: 15 s [PROPOSAL].</summary>
    public static readonly TimeSpan Order = TimeSpan.FromSeconds(15);

    /// <summary>Time on the air of a six-part situation report (tilanneilmoitus): 20 s [PROPOSAL].</summary>
    public static readonly TimeSpan SituationReport = TimeSpan.FromSeconds(20);

    /// <summary>The wait when two or more start at once on a free net, while the senders settle who speaks: 5 s [PROPOSAL].</summary>
    public static readonly TimeSpan CollisionWait = TimeSpan.FromSeconds(5);

    /// <summary>The radio rules with the values above; the simulation's default (<see cref="RadioRules.Default"/>).</summary>
    public static RadioRules Rules { get; } = new(
        AdvanceReportSeconds: AdvanceReport.TotalSeconds,
        OrderSeconds: Order.TotalSeconds,
        SituationReportSeconds: SituationReport.TotalSeconds);

    /// <summary>The time on the air of a message of <paramref name="kind"/>.</summary>
    public static TimeSpan Airtime(MessageKind kind) => kind switch
    {
        MessageKind.AdvanceReport => AdvanceReport,
        MessageKind.Order => Order,
        MessageKind.SituationReport => SituationReport,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown message kind."),
    };
}
