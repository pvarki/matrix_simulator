using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Platoons;
using Twin.Sim.Scenarios;
using Twin.Sim.Squads;

namespace Twin.Headless;

/// <summary>
/// A built-in platoon move for showing backlog 0025 (<c>./dev replay st1-platoon --godot</c>). The platoon (leader group
/// of five and three squads of nine) starts in one close file on the big field of <c>scenarios/st1</c> and its leader
/// is ordered 300 m east. The squads and the leader group form up and walk in the platoon formation; the messengers and
/// the forward observer stay near the platoon leader. <c>st1-platoon-wedge</c> and <c>st1-platoon-line</c> walk the same
/// route in the other formations.
/// </summary>
internal static class PlatoonDemo
{
    /// <summary>The demo in platoon file.</summary>
    public const string FileName = "st1-platoon";

    /// <summary>The demo in platoon wedge.</summary>
    public const string WedgeName = "st1-platoon-wedge";

    /// <summary>The demo in joukkueavorivi: the squads in open line side by side.</summary>
    public const string LineName = "st1-platoon-line";

    private const string PlatoonId = "p1";

    private static readonly Vec2 Head = new(420, 574);

    private static readonly Vec2 Destination = new(720, 574);

    private static readonly (string Id, PlatoonRole Role)[] LeaderGroup =
    [
        ("jj", PlatoonRole.PlatoonLeader),
        ("jvj", PlatoonRole.Deputy),
        ("tj", PlatoonRole.ForwardObserver),
        ("l1", PlatoonRole.Messenger),
        ("l2", PlatoonRole.Messenger),
    ];

    /// <summary>The formation each demo name walks in, or null for a name that is not this demo.</summary>
    public static PlatoonFormation? FormationOf(string name) => name switch
    {
        FileName => PlatoonFormation.File,
        WedgeName => PlatoonFormation.Wedge,
        LineName => PlatoonFormation.Line,
        _ => null,
    };

    /// <summary>Creates the simulation with the platoon placed and its leader ordered east. No ticks have run yet.</summary>
    public static Simulation Create(string scenariosRoot, string runName, PlatoonFormation formation)
    {
        var map = ScenarioDefinition.Load(Path.Combine(scenariosRoot, "st1"));
        var config = new SimulationConfig(map.TickRateHz, map.Seed)
        {
            Run = BuildInfo.Run(runName),
            Leader = new ScriptedLeader(LeaderAnswer.Grant, DelaySeconds: 10, PermitRadiusMeters: 25),
            Permission = map.Permission,
            Combat = CombatRules.Default with { Doctrine = map.Doctrine },
        };
        var simulation = new Simulation(map.World.World, config);

        // One close file, 3 m apart, front to back: squad 1, the platoon leader, forward observer, messengers, squads 2
        // and 3, the deputy (as the platoon tests place it).
        var squads = Enumerable.Range(1, 3).Select(n => $"r{n}").ToList();
        string[] fileTeams = ["point", "command", "support"];
        IEnumerable<string> InFile(string squad) =>
            fileTeams.SelectMany(team => PatrolDemo.Blue.Where(m => m.Team == team).Select(m => $"{squad}.{m.Id}"));
        IEnumerable<string> Group(PlatoonRole role) => LeaderGroup.Where(m => m.Role == role).Select(m => m.Id);
        var order = InFile(squads[0])
            .Concat(Group(PlatoonRole.PlatoonLeader)).Concat(Group(PlatoonRole.ForwardObserver)).Concat(Group(PlatoonRole.Messenger))
            .Concat(squads.Skip(1).SelectMany(InFile))
            .Concat(Group(PlatoonRole.Deputy))
            .ToList();

        for (var i = 0; i < order.Count; i++)
        {
            var id = order[i];
            var squad = id.Contains('.', StringComparison.Ordinal) ? id[..id.IndexOf('.', StringComparison.Ordinal)] : null;
            var member = squad is null ? default : PatrolDemo.Blue.Single(m => $"{squad}.{m.Id}" == id);
            var weapon = member.Role == SquadRole.MachineGunner ? WeaponProfile.MachineGun : WeaponProfile.Rifle;
            simulation.AddUnit(id, Head - new Vec2(i * 3, 0), MovementProfile.Infantry,
                new Combatant(Side.Blue, RulesOfEngagement.HoldFire, weapon, squad ?? PlatoonId,
                    squad is null ? Experience.Regular : member.Experience));
        }

        foreach (var squad in squads)
        {
            simulation.AddSquad(new SquadDefinition(squad, ["command", "point", "support"],
                [.. PatrolDemo.Blue.Select(m => new SquadMember($"{squad}.{m.Id}", m.Role, m.Team))]));
        }

        simulation.AddPlatoon(new PlatoonDefinition(PlatoonId, [.. LeaderGroup.Select(m => new PlatoonMember(m.Id, m.Role))], squads, formation));
        simulation.Issue("jj", new MoveTo(Destination));
        return simulation;
    }

    /// <summary>The run is over once everyone has stood still for a while after the start.</summary>
    public static Func<bool> IsOver(Simulation simulation)
    {
        var stillSince = double.NaN;
        return () =>
        {
            if (simulation.TimeSeconds < 30 || simulation.Units.Any(u => !u.IsIdle))
            {
                stillSince = double.NaN;
                return false;
            }

            if (double.IsNaN(stillSince))
            {
                stillSince = simulation.TimeSeconds;
            }

            return simulation.TimeSeconds - stillSince >= 10;
        };
    }
}
