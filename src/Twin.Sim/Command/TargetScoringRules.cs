using Twin.Sim.Geometry;

namespace Twin.Sim.Command;

/// <summary>
/// How a fighter scores the enemies it may fire at (backlog 0024, decided 2026-12-17 with the follow-up of the same day),
/// kept in <see cref="Doctrine"/>: score = hit chance × closeness × ammunition × friendly factor × sector bonus. Free and
/// fire-area fire fire at the best one if its score reaches <see cref="Threshold"/>; return fire at the fighter's own
/// attackers (the drill's snap shots included) and machine-gun cover fire (aimed and direction bursts) against the much
/// lower <see cref="ReturnFireThreshold"/>, and an attacker that clears it comes before any other enemy.
/// <list type="bullet">
/// <item>Hit chance: the chance of an aimed shot as the soldier judges it: range, the target's posture and pit, its own
/// state and experience, relative to a point-blank shot of its weapon. Not counted: the weapon's chance at zero range
/// (so a weapon a test makes never hit still scores like any other), the forest on the sight line (the target is seen,
/// or the shot is not considered) and the fire mode (snap fire at a target seen only by its flash).</item>
/// <item>Closeness: <see cref="ClosenessMeters"/> / max(distance, <see cref="MinDistanceMeters"/>).</item>
/// <item>Ammunition (<see cref="Ammunition"/>): (rounds left / rounds carried)^<see cref="AmmunitionExponent"/>, and 1 for
/// an enemy within <see cref="CloseRangeMeters"/>: that one is shot down to the last round. It replaces the fixed
/// reserve.</item>
/// <item>Friendly factor (<see cref="Friendly(double)"/>): only living own fighters in front of the shooter, within its weapon's
/// range, count; the one nearest the line of fire. Less than <see cref="FriendlyBlockMeters"/> to the side it is 0 (no
/// shot), rising linearly to 1 at <see cref="ClearSidewaysMeters"/> or more. An enemy closer than
/// <see cref="CloseEnemyMeters"/> is shot regardless. A <c>FireAt</c> order is not scored: it fires whenever the factor is
/// above 0.</item>
/// <item>Sector bonus: <see cref="FireAreaBonus"/> inside the fighter's fire area, 1 outside it.</item>
/// </list>
/// </summary>
/// <param name="ClosenessMeters">The distance at which closeness is 1.</param>
/// <param name="MinDistanceMeters">Closer enemies count as this close: closeness is at most ClosenessMeters / this.</param>
/// <param name="AmmunitionExponent">The ammunition factor is the share of rounds left to this power (3: a cube).</param>
/// <param name="CloseRangeMeters">An enemy this close or closer ignores the ammunition factor (it counts as 1).</param>
/// <param name="FriendlyBlockMeters">An own fighter less than this far to the side of the line of fire blocks the shot.</param>
/// <param name="ClearSidewaysMeters">An own fighter this far or farther to the side of the line of fire does not matter.</param>
/// <param name="CloseEnemyMeters">An enemy closer than this is shot whatever own fighters stand on the line.</param>
/// <param name="FireAreaBonus">Multiplies the score of an enemy inside the fighter's fire area.</param>
/// <param name="Threshold">The lowest score free and fire-area fire fire at.</param>
/// <param name="ReturnFireShare">
/// The bar of return fire and cover fire as a share of <see cref="Threshold"/> (<see cref="ReturnFireThreshold"/>).
/// </param>
public sealed record TargetScoringRules(
    double ClosenessMeters, double MinDistanceMeters, double AmmunitionExponent, double CloseRangeMeters,
    double FriendlyBlockMeters, double ClearSidewaysMeters, double CloseEnemyMeters, double FireAreaBonus, double Threshold,
    double ReturnFireShare)
{
    /// <summary>
    /// The decisions of 2026-12-17 and their follow-up: 50 m, 5 m, a cube, 25 m, 1 m, 2 m, 10 m, a bonus of 3; a threshold
    /// of 0.008 and a return-fire bar a tenth of it. For a rifle (150 rounds, standing target) the tests put the threshold
    /// above 0.0028 (300 m with half its rounds: no shot) and below 0.011 (two lines of fire 375 m apart, all rounds left,
    /// engage each other), and the return-fire bar above 0.00002 (an attacker 300 m off, a tenth of the rounds left: no
    /// answer) and below 0.0036 (an attacker 500 m off, all rounds left: answered). With all its rounds a rifleman then
    /// fires at a standing enemy out to about 400 m (530 m in its fire area); with half of them out to about 200 m.
    /// </summary>
    public static TargetScoringRules Default { get; } = new(
        ClosenessMeters: 50, MinDistanceMeters: 5, AmmunitionExponent: 3, CloseRangeMeters: 25, FriendlyBlockMeters: 1,
        ClearSidewaysMeters: 2, CloseEnemyMeters: 10, FireAreaBonus: 3, Threshold: 0.008, ReturnFireShare: 0.1);

    /// <summary>
    /// The share of its weapon's rate a fighter fires at at an enemy of the hit chance <see cref="SlowFireHitChance"/>: a
    /// fifth. The other shares follow from it (<see cref="RateShare"/>), so 1 means the full rate at any enemy. Cover fire
    /// slows to this share after its opening (<see cref="CoverIntervalFactor"/>).
    /// </summary>
    public double SlowFireShare { get; init; } = 0.2;

    /// <summary>The hit chance fired at at <see cref="SlowFireShare"/> of the rate: a standing enemy 150 m from a rifle.</summary>
    public double SlowFireHitChance { get; init; } = 0.37;

    /// <summary>The hit chance from which a fighter fires at its weapon's full rate: a standing enemy 50 m from a rifle.</summary>
    public double FullFireHitChance { get; init; } = 0.7;

    /// <summary>
    /// The least share of its weapon's rate a fighter fires at, once its fire fight has begun: a rifle fires a round every
    /// 67 s. Such fire only deters.
    /// </summary>
    public double DeterrentShare { get; init; } = 0.03;

    /// <summary>
    /// How much of the fire an enemy's cover takes away: the share of its hit chance that its posture, pit and the forest
    /// leave counts to this power. Under 1, so cover thins out the fire less than it cuts the hit chance: fire at a covered
    /// enemy also keeps its head down.
    /// </summary>
    public double CoverExponent { get; init; } = 0.7;

    /// <summary>
    /// Fire at less than this share of the weapon's rate only deters. Before its fire fight has begun, a fighter does not open
    /// fire at an enemy so far off that one standing in the open there would draw no more: about 235 m for a rifle. Later an
    /// attacker that draws no more comes after a better target.
    /// </summary>
    public double OpenFireShare { get; init; } = 0.05;

    /// <summary>
    /// A fire fight is over for a fighter once neither it nor its squad has fired or been fired on for this long: 5 minutes.
    /// Also, a machine gunner that has seen no enemy for this long gets a new opening of its cover fire.
    /// </summary>
    public double NewContactAfterSeconds { get; init; } = 300;

    /// <summary>How long after a machine gunner first sees an enemy its cover fire keeps its full rate: 10 s.</summary>
    public double OpeningFireSeconds { get; init; } = 10;

    /// <summary>
    /// The share of its weapon's rate a fighter fires at an enemy at (backlog 0029, FD1): the better the hit chance, the
    /// denser the fire. A power of <paramref name="openChance"/>, 1 from <see cref="FullFireHitChance"/> up and
    /// <see cref="SlowFireShare"/> at <see cref="SlowFireHitChance"/>, times <paramref name="exposure"/> to the power
    /// <see cref="CoverExponent"/>, and never less than <see cref="DeterrentShare"/>. At an enemy within
    /// <see cref="CloseRangeMeters"/> (<paramref name="targetMeters"/>) always 1.
    /// </summary>
    /// <param name="openChance">
    /// The chance to hit an enemy standing in the open that far off, relative to a point-blank shot.
    /// </param>
    /// <param name="exposure">The share of that chance the enemy's posture and pit and the forest in between leave.</param>
    /// <param name="targetMeters">How far off the enemy is.</param>
    public double RateShare(double openChance, double exposure, double targetMeters)
    {
        if (SlowFireShare is <= 0 or >= 1 || targetMeters <= CloseRangeMeters)
        {
            return 1;
        }

        var exponent = Math.Log(SlowFireShare) / Math.Log(SlowFireHitChance / FullFireHitChance);
        var byRange = Math.Min(1, Math.Pow(openChance / FullFireHitChance, exponent));
        return Math.Max(DeterrentShare, byRange * Math.Pow(exposure, CoverExponent));
    }

    /// <summary>
    /// The factor on a machine gunner's time between bursts of cover fire (backlog 0024 D5; whether it should follow
    /// <see cref="RateShare"/> is open, 0029 Q4): 1 within <see cref="OpeningFireSeconds"/> of its contact starting
    /// (<paramref name="contactStartedAt"/>) or at an aim point within <see cref="CloseRangeMeters"/>
    /// (<paramref name="targetMeters"/>), otherwise 1 / <see cref="SlowFireShare"/>.
    /// </summary>
    public double CoverIntervalFactor(double now, double contactStartedAt, double targetMeters) =>
        now - contactStartedAt <= OpeningFireSeconds + 1e-9 || targetMeters <= CloseRangeMeters || SlowFireShare <= 0
            ? 1
            : 1 / SlowFireShare;

    /// <summary>The lowest score return fire at an attacker and machine-gun cover fire fire at.</summary>
    public double ReturnFireThreshold => Threshold * ReturnFireShare;

    /// <summary>
    /// The ammunition factor of a shot at an enemy <paramref name="distance"/> meters away with <paramref name="roundsLeft"/>
    /// of <paramref name="roundsCarried"/> rounds: 1 within <see cref="CloseRangeMeters"/>, otherwise the share of rounds
    /// left to the power <see cref="AmmunitionExponent"/>.
    /// </summary>
    public double Ammunition(double distance, int roundsLeft, int roundsCarried) =>
        distance <= CloseRangeMeters || roundsCarried <= 0 ? 1 : Math.Pow((double)roundsLeft / roundsCarried, AmmunitionExponent);

    /// <summary>
    /// The friendly factor of one living own fighter for a shot along the unit vector <paramref name="direction"/>:
    /// <see cref="Friendly(double)"/> by how far it is to the side, and 1 for one beside or behind the shooter or beyond
    /// <paramref name="rangeMeters"/>.
    /// </summary>
    /// <param name="direction">The direction of fire, a unit vector.</param>
    /// <param name="toFriend">From the shooter to the own fighter.</param>
    /// <param name="rangeMeters">The weapon's maximum range.</param>
    public double Friendly(Vec2 direction, Vec2 toFriend, double rangeMeters)
    {
        var along = direction.Dot(toFriend);
        return along <= 0 || along > rangeMeters
            ? 1
            : Friendly(Math.Abs((direction.X * toFriend.Y) - (direction.Y * toFriend.X)));
    }

    /// <summary>
    /// The friendly factor of one own fighter <paramref name="sideways"/> meters to the side of the line of fire: 0 below
    /// <see cref="FriendlyBlockMeters"/>, rising linearly to 1 at <see cref="ClearSidewaysMeters"/>.
    /// </summary>
    public double Friendly(double sideways) =>
        sideways < FriendlyBlockMeters ? 0
        : sideways >= ClearSidewaysMeters ? 1
        : (sideways - FriendlyBlockMeters) / (ClearSidewaysMeters - FriendlyBlockMeters);
}
