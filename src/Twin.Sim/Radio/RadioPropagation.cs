using Twin.Sim.Geometry;
using Twin.Sim.Terrain;

namespace Twin.Sim.Radio;

/// <summary>
/// The link budget of backlog 0027 task 2, from the radio-coverage digest: received power is
/// <c>P_TX + G_TX + G_RX − L_path</c>, where the path loss is the log-distance model
/// <c>PL(d0) + 10 n log10(d / d0)</c> over the distance between the antennas, plus the knife-edge loss of the worst ridge
/// on the height profile between them. The log-distance model already stands for the ground along the straight line between
/// the two antennas' ground points, so a ridge costs only what it adds to that ground: flat or evenly sloping ground adds
/// nothing, and a small bump next to nothing. No forest depth and no random shadowing yet.
/// </summary>
public static class RadioPropagation
{
    private const double SpeedOfLight = 299_792_458;

    /// <summary>
    /// The power in dBm with which <paramref name="listener"/>'s radio at <paramref name="to"/> receives
    /// <paramref name="sender"/>'s radio at <paramref name="from"/>, on the sender's frequency.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static double ReceivedPowerDbm(ITerrain terrain, RadioSet sender, Vec2 from, RadioSet listener, Vec2 to, RadioRules rules)
    {
        ArgumentNullException.ThrowIfNull(sender);
        ArgumentNullException.ThrowIfNull(listener);
        return sender.TransmitPowerDbm + sender.AntennaGainDbi + listener.AntennaGainDbi -
            PathLossDb(terrain, from, sender.AntennaHeightMeters, to, listener.AntennaHeightMeters, sender.FrequencyMHz, rules);
    }

    /// <summary>The jamming power in dBm that <paramref name="jammer"/> at <paramref name="from"/> puts into <paramref name="listener"/>'s radio at <paramref name="to"/>.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static double JammingPowerDbm(ITerrain terrain, Jammer jammer, Vec2 from, RadioSet listener, Vec2 to, RadioRules rules)
    {
        ArgumentNullException.ThrowIfNull(jammer);
        ArgumentNullException.ThrowIfNull(listener);
        return jammer.PowerDbm + jammer.AntennaGainDbi + listener.AntennaGainDbi -
            PathLossDb(terrain, from, jammer.AntennaHeightMeters, to, listener.AntennaHeightMeters, listener.FrequencyMHz, rules);
    }

    /// <summary>
    /// Knife-edge diffraction loss in dB for the Fresnel parameter <paramref name="v"/> (ITU-R P.526):
    /// <c>6.9 + 20 log10(√((v − 0.1)² + 1) + v − 0.1)</c> for v &gt; −0.78, else 0.
    /// </summary>
    public static double KnifeEdgeLossDb(double v) =>
        v <= -0.78 ? 0 : 6.9 + (20 * Math.Log10(Math.Sqrt(((v - 0.1) * (v - 0.1)) + 1) + v - 0.1));

    /// <summary>Free-space loss in dB: <c>20 log10(d km) + 20 log10(f MHz) + 32.44</c>.</summary>
    public static double FreeSpaceLossDb(double distanceMeters, double frequencyMHz) =>
        (20 * Math.Log10(distanceMeters / 1000)) + (20 * Math.Log10(frequencyMHz)) + 32.44;

    private static double PathLossDb(
        ITerrain terrain, Vec2 from, double fromHeight, Vec2 to, double toHeight, double frequencyMHz, RadioRules rules)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(rules);
        var groundFrom = terrain.HeightAt(from);
        var groundTo = terrain.HeightAt(to);
        var antennaFrom = groundFrom + fromHeight;
        var antennaTo = groundTo + toHeight;
        var across = (to - from).Length;
        var rise = antennaTo - antennaFrom;
        var d0 = rules.ReferenceDistanceMeters;
        var distance = Math.Max(Math.Sqrt((across * across) + (rise * rise)), d0);
        var logDistance = FreeSpaceLossDb(d0, frequencyMHz) + (10 * rules.PathLossExponent * Math.Log10(distance / d0));
        return logDistance + RidgeLossDb(terrain, from, to, across, groundFrom, groundTo, antennaFrom, antennaTo, frequencyMHz, rules);
    }

    // The loss of the worst ridge: the most that a profile point above the ground line adds to the knife-edge loss the ground
    // line itself would have there.
    private static double RidgeLossDb(
        ITerrain terrain, Vec2 from, Vec2 to, double across, double groundFrom, double groundTo, double antennaFrom,
        double antennaTo, double frequencyMHz, RadioRules rules)
    {
        var steps = (int)Math.Ceiling(across / rules.ProfileStepMeters);
        if (steps < 2)
        {
            return 0;
        }

        var wavelength = SpeedOfLight / (frequencyMHz * 1e6);
        var worst = 0.0;
        for (var k = 1; k < steps; k++)
        {
            var t = (double)k / steps;
            var ground = terrain.HeightAt(from + ((to - from) * t));
            var groundLine = groundFrom + (t * (groundTo - groundFrom));
            if (ground <= groundLine)
            {
                continue;
            }

            var antennaLine = antennaFrom + (t * (antennaTo - antennaFrom));
            var d1 = t * across;
            var d2 = (1 - t) * across;
            var perMeter = Math.Sqrt(2 * (d1 + d2) / (wavelength * d1 * d2)); // Fresnel parameter per meter of height
            var added = KnifeEdgeLossDb((ground - antennaLine) * perMeter) - KnifeEdgeLossDb((groundLine - antennaLine) * perMeter);
            worst = Math.Max(worst, added);
        }

        return worst;
    }
}
