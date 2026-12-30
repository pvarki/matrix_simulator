namespace Twin.Sim.Radio;

/// <summary>The kind of a radio message (backlog 0027): it sets the message's time on the air.</summary>
public enum MessageKind
{
    /// <summary>A short advance report (ennakkoilmoitus): contact, a casualty, a halt.</summary>
    AdvanceReport,

    /// <summary>An order.</summary>
    Order,

    /// <summary>A six-part situation report (tilanneilmoitus).</summary>
    SituationReport,
}

/// <summary>Why the net refused a message (backlog 0027).</summary>
public enum TransmitRefusalReason
{
    /// <summary>No unit has the sender's id.</summary>
    UnknownSender,

    /// <summary>The sender carries no radio.</summary>
    NoRadio,

    /// <summary>The radio's carrier is out of action, so the radio is out of use.</summary>
    CarrierOutOfAction,
}

/// <summary>Why the net refused a message, returned by <see cref="Simulation.TryTransmit"/>.</summary>
/// <param name="Reason">Why it was refused.</param>
/// <param name="Text">The refusal as a sentence, as logged in <see cref="Events.TransmissionRefused"/>.</param>
public sealed record TransmitRefusal(TransmitRefusalReason Reason, string Text);

/// <summary>
/// A message on a radio net (backlog 0027). The net does not look inside the payload: it decides only whether, when
/// and to whom the message arrives.
/// </summary>
/// <param name="Id">The message, unique in the run, counting from 1.</param>
/// <param name="SenderId">Who sent it.</param>
/// <param name="NetId">The net it goes out on: the sender's radio's net.</param>
/// <param name="Kind">The kind of message, which sets its time on the air.</param>
/// <param name="Payload">
/// What is said: a platoon leader's order, an <see cref="Orders.OrderRefusal"/> or an <see cref="Orders.OrderLapse"/>
/// (backlog 0025); reports later (0024).
/// </param>
public sealed record RadioMessage(int Id, string SenderId, string NetId, MessageKind Kind, object Payload);

/// <summary>What <see cref="Simulation.TryTransmit"/> returns: the accepted message, or why it was refused.</summary>
/// <param name="Message">The message, queued for the net; null if refused.</param>
/// <param name="Refusal">Why the net refused it; null if accepted.</param>
public sealed record TransmitResult(RadioMessage? Message, TransmitRefusal? Refusal);

/// <summary>
/// How long each kind of message is on the air, and the wait when two start at once (backlog 0027). Doctrine values,
/// [PROPOSAL] until studied.
/// </summary>
/// <param name="AdvanceReportSeconds">Time on the air of an advance report.</param>
/// <param name="OrderSeconds">Time on the air of an order.</param>
/// <param name="SituationReportSeconds">Time on the air of a situation report.</param>
/// <param name="CollisionWaitSeconds">
/// When two or more senders queue a message on a free net at the same time, the first waits this long before it goes
/// on the air, while they settle who speaks.
/// </param>
public sealed record RadioRules(
    double AdvanceReportSeconds, double OrderSeconds, double SituationReportSeconds, double CollisionWaitSeconds = 5)
{
    /// <summary>Advance report 5 s, order 15 s, situation report 20 s; 5 s wait when two start at once.</summary>
    public static RadioRules Default { get; } = new(AdvanceReportSeconds: 5, OrderSeconds: 15, SituationReportSeconds: 20);

    /// <summary>The time on the air of a message of <paramref name="kind"/>, in seconds.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind.</exception>
    public double AirtimeSeconds(MessageKind kind) => kind switch
    {
        MessageKind.AdvanceReport => AdvanceReportSeconds,
        MessageKind.Order => OrderSeconds,
        MessageKind.SituationReport => SituationReportSeconds,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown message kind."),
    };
}
