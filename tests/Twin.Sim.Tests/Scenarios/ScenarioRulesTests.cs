using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Scenarios;

/// <summary>
/// The <c>rules</c> section of a v2 scenario file (pvarki/markdown-projectmatrix-pm#87, C3 and M1): calibration values
/// for combat (posture, suppression, doctrine and drill, observation), squad doctrine, infantry movement, the three
/// weapons and whether soldiers dig. A file names only the values it changes; everything else keeps the simulation's defaults. Key names are
/// pinned, so renaming a C# parameter cannot change the file format silently.
/// </summary>
public class ScenarioRulesTests
{
    // ETRS points; local = ETRS − (385000, 6672000). The map is 500 m × 200 m.
    private static string File(string rules) => $$"""
        {
          "schemaVersion": 2,
          "rules": {{rules}},
          "units": [ { "id": "blue-1", "position": [385080.0, 6672101.0], "side": "blue" } ],
          "squads": [
            { "id": "r1", "start": [385080.0, 6672040.0], "formation": "file", "teams": ["a"],
              "members": [ { "id": "rj", "role": "squadLeader", "team": "a" }, { "id": "k1", "role": "rifleman", "team": "a" } ],
              "corridor": { "centerline": [[385080.0, 6672040.0], [385420.0, 6672040.0]], "width": 80, "softMargin": 25, "softPenalty": 1 } }
          ],
          "leader": { "answer": "grant", "delaySeconds": 20, "permitRadius": 10 }
        }
        """;

    private static InvalidDataException Fails(string rules) =>
        Assert.Throws<InvalidDataException>(() => TestScenarioFolder.Load(File(rules)));

    [Fact]
    public void A_rules_section_changes_only_the_values_it_names()
    {
        var config = TestScenarioFolder.Load(File("""{ "combat": { "pinnedSeconds": 30 } }""")).Config;

        Assert.Equal(CombatRules.Default with { PinnedSeconds = 30 }, config.Combat);
        Assert.Equal(SquadDoctrine.Default, config.SquadDoctrine);
    }

    [Fact]
    public void Nested_values_keep_their_neighbours()
    {
        var config = TestScenarioFolder.Load(File("""
            { "combat": { "prone": { "eyeHeight": 0.4 }, "suppression": { "regular": { "accuracy": 0.9 } } } }
            """)).Config;

        var expected = CombatRules.Default with
        {
            Prone = CombatRules.Default.Prone with { EyeHeight = 0.4 },
            Suppression = SuppressionRules.Default with { Regular = SuppressionRules.Default.Regular with { Accuracy = 0.9 } },
        };
        Assert.Equal(expected, config.Combat);
    }

    [Fact]
    public void The_spec_shooting_rules_can_be_written_in_a_file()
    {
        var scenario = TestScenarioFolder.Load(File("""
            {
              "combat": {
                "standing": { "eyeHeight": 1.6, "aimHeight": 1.0, "speedFactor": 1.0, "sizeFactor": 1.0 },
                "pinnedSeconds": 60,
                "suppression": {
                  "regular": { "accuracy": 1.0, "dispersion": 1.0, "reactionSeconds": 1.5, "suppressionThreshold": 1.0, "pressureHalfLifeSeconds": 4 },
                  "snap": { "hitFactor": 0.25, "dispersionMils": 6 },
                  "crackRadiusMeters": 2
                },
                "doctrine": {
                  "drill": { "snapShots": 3, "coverSearchMeters": 20, "searchGridMeters": 2, "fireSectorHalfAngleDegrees": 30, "reserveFraction": 0.2 }
                },
                "observation": "off"
              },
              "weapons": {
                "rifle": {
                  "hitProbabilityAtZero": 0.6, "hitFalloffMeters": 150, "maxRangeMeters": 600, "secondsPerShot": 2, "rounds": 150,
                  "soundRangeMeters": 1500, "flashSeconds": 2, "suppressionPerRound": 1.2, "roundsPerBurst": 1, "snapSecondsPerShot": 0.7
                }
              }
            }
            """));

        Assert.Equal(SpecShooting.Rules, scenario.Config.Combat);
        Assert.True(scenario.Config.Combat.Observation.IsOff);
        Assert.Equal(SpecShooting.Rifle, scenario.Units.Single().Combatant!.Weapon);
    }

    [Fact]
    public void Observation_values_can_be_calibrated()
    {
        var config = TestScenarioFolder.Load(File("""{ "combat": { "observation": { "regularSeconds": 2 } } }""")).Config;

        Assert.Equal(ObservationRules.Default with { RegularSeconds = 2 }, config.Combat.Observation);
        Assert.False(config.Combat.Observation.IsOff);
    }

    [Theory]
    [InlineData("""{ }""", true)]
    [InlineData("""{ "digging": true }""", true)]
    [InlineData("""{ "digging": false }""", false)]
    public void Digging_is_on_unless_the_rules_switch_it_off(string rules, bool digs)
    {
        var scenario = TestScenarioFolder.Load(File(rules));
        var simulation = scenario.CreateSimulation(LeaderAnswer.Grant);

        Assert.Equal(DiggingRules.Default with { Enabled = digs }, scenario.Config.Digging);
        Assert.Equal(digs, simulation.Config.Digging.Enabled);
        Assert.Equal(digs, Scenario.FromDefinition(scenario).Build().Simulation.Config.Digging.Enabled);
    }

    [Fact]
    public void Squad_doctrine_movement_and_weapon_rules_reach_the_simulation()
    {
        var scenario = TestScenarioFolder.Load(File("""
            {
              "squad": { "intervalMeters": 20, "voiceRangeMeters": 50 },
              "movement": { "infantry": { "openMps": 2 } },
              "weapons": { "rifle": { "maxRangeMeters": 300 } }
            }
            """));
        var simulation = scenario.CreateSimulation(LeaderAnswer.Grant);

        Assert.Equal(SquadDoctrine.Default with { IntervalMeters = 20, VoiceRangeMeters = 50 }, simulation.Config.SquadDoctrine);
        var gap = simulation.GetUnit("rj").Position.Xy.DistanceTo(simulation.GetUnit("k1").Position.Xy);
        Assert.True(Math.Abs(gap - 20) < 1e-9, $"k1 starts {gap} m from rj, expected the 20 m interval");

        var infantry = MovementProfile.Infantry with { OpenMps = 2 };
        Assert.Equal(infantry, simulation.GetUnit("blue-1").Profile);
        Assert.Equal(infantry, simulation.GetUnit("k1").Profile);

        Assert.Equal(WeaponProfile.Rifle with { MaxRangeMeters = 300 }, simulation.GetUnit("blue-1").Combatant!.Weapon);
        Assert.Equal(WeaponProfile.Rifle with { MaxRangeMeters = 300 }, simulation.GetUnit("k1").Combatant!.Weapon);
    }

    [Theory]
    [InlineData("""{ "combat": { "pinnedSeconds": -1 } }""", "$.rules.combat.pinnedSeconds")]
    [InlineData("""{ "combat": { "pinnedSeconds": 1e999 } }""", "$.rules.combat.pinnedSeconds")]
    [InlineData("""{ "combat": { "pinnedSeconds": "60" } }""", "$.rules.combat.pinnedSeconds")]
    [InlineData("""{ "squad": { "intervalMeters": -5 } }""", "$.rules.squad.intervalMeters")]
    [InlineData("""{ "weapons": { "rifle": { "rounds": 2.5 } } }""", "$.rules.weapons.rifle.rounds")]
    [InlineData("""{ "weapons": { "rifle": { "rounds": -1 } } }""", "$.rules.weapons.rifle.rounds")]
    [InlineData("""{ "combat": { "suppression": { "regular": { "accuracy": -0.1 } } } }""", "$.rules.combat.suppression.regular.accuracy")]
    [InlineData("""{ "combat": { "doctrine": { "drill": { "snapShots": 1.5 } } } }""", "$.rules.combat.doctrine.drill.snapShots")]
    [InlineData("""{ "combat": { "doctrine": { "returnFireOverridesFireAt": 1 } } }""", "$.rules.combat.doctrine.returnFireOverridesFireAt")]
    [InlineData("""{ "combat": { "doctrine": { "permissionAnswers": "later" } } }""", "$.rules.combat.doctrine.permissionAnswers")]
    [InlineData("""{ "combat": { "observation": "on" } }""", "$.rules.combat.observation")]
    [InlineData("""{ "digging": "off" }""", "$.rules.digging")]
    [InlineData("""{ "combat": { "standing": 1 } }""", "$.rules.combat.standing")]
    [InlineData("""{ "movement": { "infantry": { "maxSlope": -0.1 } } }""", "$.rules.movement.infantry.maxSlope")]
    public void A_negative_or_non_finite_rule_value_fails_with_its_path(string rules, string path)
    {
        var error = Fails(rules);

        Assert.Contains(path + ":", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "combat": { "pinnedSecs": 30 } }""", "$.rules.combat.pinnedSecs")]
    [InlineData("""{ "weaponz": {} }""", "$.rules.weaponz")]
    [InlineData("""{ "weapons": { "rifle": { "class": "machineGun" } } }""", "$.rules.weapons.rifle.class")]
    [InlineData("""{ "weapons": { "bazooka": {} } }""", "$.rules.weapons.bazooka")]
    [InlineData("""{ "movement": { "infantry": { "canRappel": true } } }""", "$.rules.movement.infantry.canRappel")]
    [InlineData("""{ "combat": { "observation": { "isOff": true } } }""", "$.rules.combat.observation.isOff")]
    [InlineData("""{ "movement": { "infantry": { "maxBaseSpeed": 3 } } }""", "$.rules.movement.infantry.maxBaseSpeed")]
    [InlineData("""{ "squad": { "coverFire": {} } }""", "$.rules.squad.coverFire")] // off (null) unless a demo turns it on
    public void An_unknown_rules_key_names_its_path(string rules, string path)
    {
        var error = Fails(rules);

        Assert.Contains(path + ":", error.Message, StringComparison.Ordinal);
        Assert.Contains("unknown", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The keys of each section of <c>rules</c>, as the error for an unknown key lists them.</summary>
    public static TheoryData<string, string> RulesKeys() => new()
    {
        { "", "combat, digging, movement, squad, weapons" },
        {
            "combat",
            "canopyHeightMeters, crouching, doctrine, flashTransmission, forestAttenuationMeters, observation, pinnedSeconds, " +
            "postureChangeSeconds, prone, sightSampleMeters, standing, suppressedHitFactor, suppression, visibleTransmission, " +
            "woundedHitFactor, woundedSpeedFactor"
        },
        { "combat.standing", "aimHeight, eyeHeight, sizeFactor, speedFactor" },
        { "combat.crouching", "aimHeight, eyeHeight, sizeFactor, speedFactor" },
        { "combat.prone", "aimHeight, eyeHeight, sizeFactor, speedFactor" },
        {
            "combat.suppression",
            "aimed, conscript, crackRadiusMeters, crouchingCover, flashObservationFactor, heavyFactor, lightFactor, proneCover, " +
            "regular, releaseFraction, snap, specialForces, standingCover, underFireMeters"
        },
        { "combat.suppression.conscript", "accuracy, dispersion, pressureHalfLifeSeconds, reactionSeconds, suppressionThreshold" },
        { "combat.suppression.regular", "accuracy, dispersion, pressureHalfLifeSeconds, reactionSeconds, suppressionThreshold" },
        { "combat.suppression.specialForces", "accuracy, dispersion, pressureHalfLifeSeconds, reactionSeconds, suppressionThreshold" },
        { "combat.suppression.aimed", "dispersionMils, hitFactor" },
        { "combat.suppression.snap", "dispersionMils, hitFactor" },
        { "combat.doctrine", "drill, permissionAnswers, returnFireOverridesFireAt" },
        { "combat.doctrine.drill", "coverSearchMeters, fireSectorHalfAngleDegrees, reserveFraction, searchGridMeters, snapShots" },
        {
            "combat.observation",
            "conscriptSeconds, fieldOfViewFactor, fieldOfViewHalfAngleDegrees, firedUponBearingErrorDegrees, firedUponMemorySeconds, " +
            "firedUponRangeErrorFraction, focusHalfAngleDegrees, forgetRadiusMeters, openLineErrorFactor, radiusGrowthMetersPerSecond, " +
            "referenceDistanceMeters, regularSeconds, reportBearingErrorDegrees, reportRangeErrorFraction, specialForcesSeconds, " +
            "trackStepMeters"
        },
        {
            "squad",
            "advance, defencePreparation, edgeDeploymentSeconds, edgeInsetMeters, experiencedReactionSeconds, firingPositions, " +
            "forwardCrossingDegrees, frontMarginDegrees, heavilySuppressedDelayFactor, inexperiencedReactionSeconds, intervalMeters, " +
            "leaderSpeedFactor, localSearchMeters, minimumGapMeters, moveOffShare, openLineIntervalMeters, platoonOrderWaitSeconds, regroupMeters, relaySeconds, " +
            "secondLineDepthMeters, sectorWidthDegrees, stragglerMeters, suppressedDelayFactor, takeoverSeconds, teamShareWidening, " +
            "trackReportMeters, voiceRangeMeters"
        },
        {
            "squad.firingPositions",
            "concealmentWeight, coverWeight, distanceWeightPerMeter, fighterSearchMeters, heightWeightPerMeter, " +
            "openGroundWeightPerMeter, retrySeconds, squadLeaderSearchMeters, superiorityFactor, superiorityWindowSeconds, " +
            "teamLeaderSearchMeters, teamStillFiring"
        },
        {
            "squad.advance",
            "assaultDistanceMeters, boundMaxMeters, boundMinAheadMeters, detourMaxMeters, exposedShare, exposedWayWeightPerMeter, " +
            "inLineDepthMeters, nearRouteFraction, nearRouteMaxMeters, objectiveRadiusMeters, openWayWeightPerMeter, " +
            "outOfContactSeconds, retrySeconds, rushMaxSeconds, rushMinSeconds, rushSpeedFactor, sameEnemyDegrees, searchGridMeters"
        },
        {
            "squad.defencePreparation",
            "backupFarMeters, backupNearMeters, enabled, exchangeTurnDegrees, flankHalfAngleDegrees, flankRadiusMeters, " +
            "settleWaitSeconds"
        },
        { "movement", "infantry" },
        { "movement.infantry", "bogMps, eyeHeightMeters, fieldMps, forestMps, maxSlope, openMps, roadMps" },
        { "weapons", "heavyMachineGun, machineGun, rifle" },
        {
            "weapons.rifle",
            "flashSeconds, hitFalloffMeters, hitProbabilityAtZero, maxRangeMeters, rounds, roundsPerBurst, secondsPerShot, " +
            "snapSecondsPerShot, soundRangeMeters, suppressionPerRound"
        },
        {
            "weapons.machineGun",
            "flashSeconds, hitFalloffMeters, hitProbabilityAtZero, maxRangeMeters, rounds, roundsPerBurst, secondsPerShot, " +
            "snapSecondsPerShot, soundRangeMeters, suppressionPerRound"
        },
        {
            "weapons.heavyMachineGun",
            "flashSeconds, hitFalloffMeters, hitProbabilityAtZero, maxRangeMeters, rounds, roundsPerBurst, secondsPerShot, " +
            "snapSecondsPerShot, soundRangeMeters, suppressionPerRound"
        },
    };

    [Theory]
    [MemberData(nameof(RulesKeys))]
    public void The_rules_keys_are_pinned(string section, string keys)
    {
        // An unknown key in the section; the error lists the section's keys.
        var names = section.Length == 0 ? [] : section.Split('.');
        var rules = names.Reverse().Aggregate("""{ "unknownKey": 0 }""", (inner, name) => $$"""{ "{{name}}": {{inner}} }""");

        var error = Fails(rules);

        var path = string.Join('.', ["$", "rules", .. names, "unknownKey"]);
        Assert.Contains($"{path}: unknown key; expected one of {keys}.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FromDefinition_uses_the_files_world_and_rules()
    {
        var definition = TestScenarioFolder.Load(File("""{ "combat": { "pinnedSeconds": 30 }, "squad": { "relaySeconds": 4 } }"""));

        var run = Scenario.FromDefinition(definition)
            .WithFighter("blue-1", new Vec2(80, 101), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();

        Assert.Same(definition.World.World, run.Terrain);
        Assert.Equal(definition.Config, run.Simulation.Config);
        Assert.Equal(30, run.Simulation.Config.Combat.PinnedSeconds);
        Assert.Equal(["blue-1"], run.Simulation.Units.Select(u => u.Id));
    }
}
