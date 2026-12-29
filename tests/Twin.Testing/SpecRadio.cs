using Twin.Sim.Radio;

namespace Twin.Testing;

/// <summary>
/// The starting values of backlog 0027, the platoon's radio net: how long each kind of message is on the air (task 1),
/// and the radio set, propagation, jamming and relaying (task 2). Values marked [PROPOSAL] in the backlog until studied. Tests compute their expectations from these, so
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

    // --- Task 2: propagation, jamming and relaying. All [PROPOSAL] until studied. ---

    /// <summary>The handheld's frequency: the middle of 300–512 MHz.</summary>
    public const double HandheldFrequencyMHz = 406;

    /// <summary>The handheld's transmit power: 2 W.</summary>
    public const double HandheldPowerDbm = 33;

    /// <summary>The handheld's antenna gain, sending and receiving.</summary>
    public const double HandheldGainDbi = 0;

    /// <summary>How high above the ground the handheld's antenna is.</summary>
    public const double HandheldAntennaHeightMeters = 1.5;

    /// <summary>The weakest signal the handheld still receives.</summary>
    public const double HandheldSensitivityDbm = -110;

    /// <summary>The path loss exponent: it stands for the forest until forest depth is modelled.</summary>
    public const double PathLossExponent = 3.5;

    /// <summary>The log-distance model's reference distance; the loss there is free-space loss.</summary>
    public const double ReferenceDistanceMeters = 1;

    /// <summary>A jammer's transmit power: 50 W.</summary>
    public const double JammerPowerDbm = 47;

    /// <summary>A listener gets a message only if the signal is at least this much stronger than the jamming.</summary>
    public const double JammingMarginDb = 0;

    /// <summary>A relay queues a message this long after it received it.</summary>
    public static readonly TimeSpan RelayDelay = TimeSpan.FromSeconds(5);

    /// <summary>A squad leader's UHF handheld, the default radio set (<see cref="RadioSet.UhfHandheld"/>).</summary>
    public static RadioSet Handheld { get; } = new(
        Name: "UHF handheld",
        FrequencyMHz: HandheldFrequencyMHz,
        TransmitPowerDbm: HandheldPowerDbm,
        AntennaGainDbi: HandheldGainDbi,
        AntennaHeightMeters: HandheldAntennaHeightMeters,
        SensitivityDbm: HandheldSensitivityDbm);

    /// <summary>A jammer with the values above (<see cref="Jammer.Default"/>), its antenna as high as the handheld's.</summary>
    public static Jammer Jammer { get; } = new(
        PowerDbm: JammerPowerDbm, AntennaGainDbi: HandheldGainDbi, AntennaHeightMeters: HandheldAntennaHeightMeters);

    /// <summary>Free-space loss in dB, as in the radio-coverage digest: <c>20 log10(d km) + 20 log10(f MHz) + 32.44</c>.</summary>
    public static double FreeSpaceLossDb(double distanceMeters, double frequencyMHz = HandheldFrequencyMHz) =>
        (20 * Math.Log10(distanceMeters / 1000)) + (20 * Math.Log10(frequencyMHz)) + 32.44;

    /// <summary>Log-distance path loss over ground with no ridge: <c>PL(d0) + 10 n log10(d / d0)</c>.</summary>
    public static double FlatPathLossDb(double distanceMeters, double frequencyMHz = HandheldFrequencyMHz) =>
        FreeSpaceLossDb(ReferenceDistanceMeters, frequencyMHz) +
        (10 * PathLossExponent * Math.Log10(distanceMeters / ReferenceDistanceMeters));

    /// <summary>
    /// How far a handheld sending with <paramref name="powerDbm"/> reaches another handheld over ground with no ridge:
    /// where the received power falls to the sensitivity (about 2.4 km at 2 W).
    /// </summary>
    public static double FlatReachMeters(double powerDbm = HandheldPowerDbm)
    {
        var budget = powerDbm + HandheldGainDbi + HandheldGainDbi - HandheldSensitivityDbm -
            FreeSpaceLossDb(ReferenceDistanceMeters);
        return ReferenceDistanceMeters * Math.Pow(10, budget / (10 * PathLossExponent));
    }

    /// <summary>
    /// The signal-to-jamming ratio in dB at a handheld <paramref name="fromSenderMeters"/> from the sending handheld and
    /// <paramref name="fromJammerMeters"/> from a jammer, over ground with no ridge.
    /// </summary>
    public static double FlatSignalToJammingDb(double fromSenderMeters, double fromJammerMeters) =>
        (HandheldPowerDbm - FlatPathLossDb(fromSenderMeters)) - (JammerPowerDbm - FlatPathLossDb(fromJammerMeters));

    /// <summary>
    /// Knife-edge diffraction loss in dB for the Fresnel parameter <paramref name="v"/> (ITU-R P.526):
    /// <c>6.9 + 20 log10(√((v − 0.1)² + 1) + v − 0.1)</c> for v &gt; −0.78, else 0.
    /// </summary>
    public static double KnifeEdgeLossDb(double v) =>
        v <= -0.78 ? 0 : 6.9 + (20 * Math.Log10(Math.Sqrt(((v - 0.1) * (v - 0.1)) + 1) + v - 0.1));

    /// <summary>
    /// The Fresnel parameter <c>v = h √(2 (d1 + d2) / (λ d1 d2))</c> for a ridge <paramref name="heightAboveLineMeters"/>
    /// above the line between the antennas, <paramref name="d1Meters"/> and <paramref name="d2Meters"/> from them.
    /// </summary>
    public static double FresnelParameter(
        double heightAboveLineMeters, double d1Meters, double d2Meters, double frequencyMHz = HandheldFrequencyMHz)
    {
        var wavelength = 299_792_458 / (frequencyMHz * 1e6);
        return heightAboveLineMeters * Math.Sqrt(2 * (d1Meters + d2Meters) / (wavelength * d1Meters * d2Meters));
    }

    /// <summary>The time on the air of a message of <paramref name="kind"/>.</summary>
    public static TimeSpan Airtime(MessageKind kind) => kind switch
    {
        MessageKind.AdvanceReport => AdvanceReport,
        MessageKind.Order => Order,
        MessageKind.SituationReport => SituationReport,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown message kind."),
    };
}
