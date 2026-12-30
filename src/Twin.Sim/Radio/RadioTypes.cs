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
/// (backlog 0025), or a squad leader's <see cref="Orders.OrderReport"/> (0024).
/// </param>
/// <param name="RelayOf">
/// For a relayed message (task 2), the original it passes on; its sender is then the relay. Null for an original.
/// </param>
public sealed record RadioMessage(
    int Id, string SenderId, string NetId, MessageKind Kind, object Payload, RadioMessage? RelayOf = null);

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
/// <param name="PathLossExponent">
/// The log-distance model's exponent <c>n</c> (task 2): it stands for the forest until forest depth is modelled.
/// </param>
/// <param name="ReferenceDistanceMeters">The log-distance model's reference distance; the loss there is free-space loss.</param>
/// <param name="JammingMarginDb">A listener gets a message only if the signal is at least this much stronger than the jamming.</param>
/// <param name="RelayDelaySeconds">A relay queues a message this long after it received it.</param>
/// <param name="ProfileStepMeters">How far apart the height profile between two antennas is sampled for ridges.</param>
public sealed record RadioRules(
    double AdvanceReportSeconds,
    double OrderSeconds,
    double SituationReportSeconds,
    double CollisionWaitSeconds = 5,
    double PathLossExponent = 3.5,
    double ReferenceDistanceMeters = 1,
    double JammingMarginDb = 0,
    double RelayDelaySeconds = 5,
    double ProfileStepMeters = 2)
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

/// <summary>
/// A kind of radio (backlog 0027 task 2): what it sends with and how weak a signal it still hears. A per-radio choice,
/// so new sets are data. Values [PROPOSAL] until studied.
/// </summary>
/// <param name="Name">The set's name, for people.</param>
/// <param name="FrequencyMHz">The one frequency it stands for: the middle of its band.</param>
/// <param name="TransmitPowerDbm">Its transmit power.</param>
/// <param name="AntennaGainDbi">Its antenna's gain, sending and receiving.</param>
/// <param name="AntennaHeightMeters">How high above the ground its antenna is.</param>
/// <param name="SensitivityDbm">The weakest signal it still receives.</param>
public sealed record RadioSet(
    string Name, double FrequencyMHz, double TransmitPowerDbm, double AntennaGainDbi, double AntennaHeightMeters,
    double SensitivityDbm)
{
    /// <summary>A squad leader's UHF handheld, the default: 406 MHz (middle of 300–512), 2 W, 0 dBi at 1.5 m, −110 dBm.</summary>
    public static RadioSet UhfHandheld { get; } = new(
        Name: "UHF handheld", FrequencyMHz: 406, TransmitPowerDbm: 33, AntennaGainDbi: 0, AntennaHeightMeters: 1.5,
        SensitivityDbm: -110);
}

/// <summary>
/// An enemy jammer (backlog 0027 task 2): a transmitter that jams one net, on the frequency of the radio it jams.
/// A first model: who jams, with what power and antenna, and anti-jamming are worth modelling better later.
/// </summary>
/// <param name="PowerDbm">Its transmit power.</param>
/// <param name="AntennaGainDbi">Its antenna's gain.</param>
/// <param name="AntennaHeightMeters">How high above the ground its antenna is.</param>
public sealed record Jammer(double PowerDbm, double AntennaGainDbi, double AntennaHeightMeters)
{
    /// <summary>The default jammer: 50 W (47 dBm), 0 dBi at 1.5 m [PROPOSAL].</summary>
    public static Jammer Default { get; } = new(PowerDbm: 47, AntennaGainDbi: 0, AntennaHeightMeters: 1.5);
}

/// <summary>Why a listener missed a message (backlog 0027 task 2).</summary>
public enum MissReason
{
    /// <summary>The signal was weaker than the listener's radio can hear.</summary>
    WeakSignal,

    /// <summary>The jamming at the listener was stronger than the signal.</summary>
    Jammed,
}
