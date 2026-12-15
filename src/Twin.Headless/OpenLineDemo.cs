using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Scenarios;
using Twin.Sim.Squads;

namespace Twin.Headless;

/// <summary>
/// Built-in demos of the open line (avorivi, backlog 0011 O1) on <c>scenarios/st1</c>, both in the big forest north of the
/// fields: a squad keeps off open fields, where there is no cover.
/// <para>
/// <c>./dev replay st1-openline</c>: the reference squad of nine walks east through the forest in file. Expecting contact,
/// its leader commands the open line past x = 160 m, and the squad moves on abreast. When the leader is past x = 250 m,
/// three red fighters (one with a machine gun) appear in the forest about 80 m ahead and fire at whoever of the squad they
/// have spotted: the contact comes from the front, where the line has all its rifles. From then on the simulation
/// decides. As in the patrol demo, red is placed only when it opens fire.
/// </para>
/// <para>
/// <c>./dev replay st1-openline-narrow</c>: the squad starts in the open line, already compressed to fit its first
/// corridor, which is only 24 m wide (as between two neighbouring squads): 2.4 m between neighbours. At the end of it
/// the leader gets a second corridor, 100 m wide, and the line opens out to its 8 m interval. The demo ends when the
/// leader has arrived at the end of the wide corridor and everyone has stopped. No enemy appears.
/// </para>
/// </summary>
internal static class OpenLineDemo
{
    /// <summary>Name of the demo with contact from the front. Its map is <c>scenarios/st1</c>.</summary>
    public const string FrontName = "st1-openline";

    /// <summary>Name of the demo with the narrow corridor.</summary>
    public const string NarrowName = "st1-openline-narrow";

    private const string SquadId = "blue";
    private const string Leader = "rj";

    // st1 local meters. The narrow demo's corridors along y = 850 are forest out to their outer limits; the road at
    // x ≈ 430 is beyond their end. The front demo's corridor along y = 880 is forest inside its 100 m; only its outer
    // limit, north of y = 930, touches a field at x ≈ 222–294.
    private static readonly Corridor FrontRoute = new([new Vec2(60, 880), new Vec2(420, 880)], 100, 25, 1, HardBoundaries: []);
    private static readonly Vec2 FrontStart = new(120, 880);
    private const double OpenLineAtX = 160;
    private const double ContactAtX = 250;

    private static readonly (string Id, Vec2 At, bool MachineGun)[] Red =
    [
        ("red-1", new Vec2(332, 872), false),
        ("red-mg", new Vec2(336, 884), true),
        ("red-2", new Vec2(330, 895), false),
    ];

    private static readonly Corridor NarrowRoute = new([new Vec2(60, 850), new Vec2(230, 850)], 24, 10, 1, HardBoundaries: []);
    private static readonly Corridor WideRoute = new([new Vec2(230, 850), new Vec2(420, 850)], 100, 25, 1, HardBoundaries: []);
    private static readonly Vec2 NarrowStart = new(100, 850);

    /// <summary>Creates the demo with contact from the front: the squad in file, ordered east. No ticks have run yet.</summary>
    public static Simulation CreateFront(string scenariosRoot) =>
        Create(scenariosRoot, FrontName, SquadFormation.File, FrontStart, FrontRoute);

    /// <summary>Creates the narrow-corridor demo: the squad in the open line, ordered into the narrow corridor.</summary>
    public static Simulation CreateNarrow(string scenariosRoot) =>
        Create(scenariosRoot, NarrowName, SquadFormation.OpenLine, NarrowStart, NarrowRoute);

    // The demo's name is the scenario in the log's RunStarted line, as in the other built-in demos (backlog 0022).
    private static Simulation Create(string scenariosRoot, string name, SquadFormation formation, Vec2 start, Corridor route)
    {
        var map = ScenarioDefinition.Load(Path.Combine(scenariosRoot, "st1"));
        var config = new SimulationConfig(map.TickRateHz, map.Seed)
        {
            Run = BuildInfo.Run(name),
            Leader = new ScriptedLeader(LeaderAnswer.Grant, DelaySeconds: 10, PermitRadiusMeters: 25),
            Permission = map.Permission,
            Combat = CombatRules.Default with { Doctrine = map.Doctrine },
        };
        var simulation = new Simulation(map.World.World, config);

        // Everyone starts in its slot of the starting formation, as on a straight route east, compressed across to fit
        // the corridor as the squad does on the move (backlog 0011 O1): the farthest slot comes to the corridor's edge.
        var squad = new SquadDefinition(
            SquadId, ["command", "point", "support"], [.. PatrolDemo.Blue.Select(m => new SquadMember(m.Id, m.Role, m.Team))], formation);
        var forward = (route.Centerline[1] - route.Centerline[0]).Normalized();
        var left = new Vec2(-forward.Y, forward.X);
        var slots = FormationSlots.For(formation, squad, config.SquadDoctrine.IntervalFor(formation));
        var farthest = slots.Max(s => Math.Abs(s.Across));
        var squeeze = farthest > route.Width / 2 ? route.Width / 2 / farthest : 1;
        foreach (var slot in slots)
        {
            var member = PatrolDemo.Blue.Single(m => m.Id == slot.UnitId);
            simulation.AddUnit(member.Id, start + (forward * slot.Along) + (left * (slot.Across * squeeze)), MovementProfile.Infantry,
                new Combatant(Side.Blue, RulesOfEngagement.ReturnFire,
                    member.Role == SquadRole.MachineGunner ? WeaponProfile.MachineGun : WeaponProfile.Rifle, SquadId, member.Experience));
        }

        simulation.AddSquad(squad);
        simulation.Issue(Leader, new MoveThroughCorridor(route));
        return simulation;
    }

    /// <summary>
    /// The front demo's script, run before every step: the open line past <see cref="OpenLineAtX"/>; past
    /// <see cref="ContactAtX"/> red is placed, and from then on each red fighter without a target fires at the nearest
    /// member of the squad it has spotted.
    /// </summary>
    public static Action FrontScript(Simulation simulation)
    {
        var openLine = false;
        var contact = false;
        return () =>
        {
            var leader = simulation.Squads.First().LeaderId is { } id ? simulation.GetUnit(id) : null;
            if (!openLine && leader is not null && leader.Position.X >= OpenLineAtX)
            {
                openLine = true;
                simulation.Issue(leader.Id, new SetSquadFormation(SquadFormation.OpenLine));
            }

            if (!contact && leader is not null && leader.Position.X >= ContactAtX)
            {
                contact = true;
                foreach (var (redId, at, machineGun) in Red)
                {
                    simulation.AddUnit(redId, at, MovementProfile.Infantry,
                        new Combatant(Side.Red, RulesOfEngagement.HoldFire, machineGun ? WeaponProfile.MachineGun : WeaponProfile.Rifle, "red"));
                    simulation.Issue(redId, new SetPosture(Posture.Prone));
                    simulation.Issue(redId, new Watch(new Vec2(-1, 0))); // toward the squad
                }
            }

            if (!contact)
            {
                return;
            }

            foreach (var (redId, _, _) in Red)
            {
                var red = simulation.GetUnit(redId);
                if (red.Health == Health.OutOfAction || red.CurrentOrder is FireAt)
                {
                    continue;
                }

                var target = PatrolDemo.Blue.Select(b => simulation.GetUnit(b.Id))
                    .Where(b => b.Health != Health.OutOfAction && simulation.KnowsOf(redId, b.Id))
                    .OrderBy(b => b.Position.Xy.DistanceTo(red.Position.Xy)).ThenBy(b => b.Id, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (target is not null)
                {
                    simulation.Issue(redId, new FireAt(target.Id));
                }
            }
        };
    }

    /// <summary>
    /// The narrow demo's script and end. The script gives the wide corridor once the leader has arrived at the end of the
    /// narrow one; the demo is over when the leader has arrived at the end of the wide corridor and everyone has stopped.
    /// Both count the leader's arrivals as the event log grows, so neither scans the whole log on every tick.
    /// </summary>
    public static (Action Script, Func<bool> IsOver) Narrow(Simulation simulation)
    {
        var scanned = 0;
        var arrivals = 0;
        var widened = false;

        void Count()
        {
            var log = simulation.EventLog;
            for (; scanned < log.Count; scanned++)
            {
                if (log[scanned] is Arrived arrived && arrived.AgentId == Leader)
                {
                    arrivals++;
                }
            }
        }

        void Script()
        {
            Count();
            if (!widened && arrivals >= 1)
            {
                widened = true;
                simulation.Issue(Leader, new MoveThroughCorridor(WideRoute));
            }
        }

        bool IsOver()
        {
            Count();
            return arrivals >= 2 && PatrolDemo.Blue.All(b => simulation.GetUnit(b.Id).IsIdle);
        }

        return (Script, IsOver);
    }
}
