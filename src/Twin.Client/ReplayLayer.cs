using System.Globalization;
using Godot;
using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.World;
using PositionKind = Twin.Sim.Squads.PositionKind;
using Side = Twin.Sim.Combat.Side;

namespace Twin.Client;

/// <summary>
/// Draws one moment of a recorded run: the corridor, cliffs, each agent's planned route and the trail it has walked,
/// permission requests, recent shots and direction bursts, observation (watch sectors, fresh sightings and spot reports,
/// where each side believes the enemy is), the pits dug in and the agents themselves as dots in their side's colour.
/// Everything comes from the event log and the scenario; pure presentation.
/// </summary>
public partial class ReplayLayer : Node2D
{
    // As long as the rifle takes between shots (WeaponProfile.Rifle), so a firing agent keeps its line while playing fast.
    private const double ShotVisibleSeconds = 2.0;

    // A fresh sighting or spot report stays on screen this long.
    private const double SightingVisibleSeconds = 4.0;

    // Beliefs whose markers lie within this many screen units of a block's corner share that label block.
    private const float LabelClusterDistance = 40f;

    // How far a watch sector is drawn from its agent.
    private const double SectorMeters = 25;

    // A pit dug in (backlog 0014) is a ring PitMeters across on the ground, but never under PitMinPixels: wide enough to
    // show around a soldier sitting in it (its dot and outline at most 16.5 px across), the ring of its remembered
    // position (13.5 px) and a squad leader's ring (22 px). The replay draws 1 px per metre and zooms with the camera,
    // so there the minimum always applies.
    private const double PitMeters = 1.5;
    private const float PitMinPixels = 26f;
    private static readonly Color PitColor = new(0.22f, 0.16f, 0.1f, 0.9f);

    /// <summary>How <see cref="CommandIssued"/> writes the order to go back to the primary positions (backlog 0013).</summary>
    private const string ReturnToPositionsCommand = "ReturnToPositions";

    private static readonly Color BlueSide = new(0.15f, 0.4f, 1f);
    private static readonly Color RedSide = new(0.9f, 0.12f, 0.12f);
    private static readonly Color NoSide = new(0.35f, 0.35f, 0.35f);

    /// <summary>A direction burst's line and ring (backlog 0016, CF10): amber, apart from fire at a unit.</summary>
    private static readonly Color DirectionFireColor = new(1f, 0.6f, 0.05f);

    private readonly IReadOnlyList<SimEvent> _events = [];
    private readonly Corridor? _corridor;
    private readonly RasterWorld _world = null!;
    private readonly CoordinateMapper _mapper = null!;

    // The voice range a spot report is shown with: the run's own squad doctrine (backlog 0004 S5a1), not a copy of it.
    private readonly double _voiceMeters;

    /// <summary>Required by Godot. Not used directly.</summary>
    public ReplayLayer()
    {
    }

    /// <summary>
    /// Creates the layer for a log recorded on <paramref name="world"/> with a squad voice range of
    /// <paramref name="voiceRangeMeters"/>.
    /// </summary>
    public ReplayLayer(
        IReadOnlyList<SimEvent> events, Corridor? corridor, RasterWorld world, CoordinateMapper mapper, double voiceRangeMeters)
    {
        _events = events;
        _corridor = corridor;
        _world = world;
        _mapper = mapper;
        _voiceMeters = voiceRangeMeters;
    }

    /// <summary>The state to draw, rebuilt from the log by <see cref="EventReplay"/>.</summary>
    public WorldSnapshot? Snapshot { get; set; }

    /// <summary>How much of what agents believe about enemies to draw (backlog 0015).</summary>
    public BeliefView Beliefs { get; set; } = BeliefView.Off;

    /// <inheritdoc />
    public override void _Draw()
    {
        if (Snapshot is null)
        {
            return;
        }

        var time = Snapshot.TimeSeconds + EventReplay.TimeTolerance;
        DrawCorridor();
        DrawCliffs();

        var font = ThemeDB.FallbackFont;
        var routes = new SortedDictionary<string, IReadOnlyList<Vec2>>(StringComparer.Ordinal);
        var trails = new SortedDictionary<string, List<Vector2>>(StringComparer.Ordinal);
        var requests = new List<(string AgentId, string BoundaryId, Vec2 At, string State)>();
        var defences = new SortedDictionary<string, (SquadDefenceAssigned Assigned, SquadDefenceReady? Ready)>(StringComparer.Ordinal);
        var primaries = new SortedDictionary<string, (SquadDefenceAssigned Assigned, SquadDefenceReady? Ready)>(StringComparer.Ordinal);
        var remembered = new SortedDictionary<string, SortedDictionary<PositionKind, SquadPositionsRemembered>>(StringComparer.Ordinal);
        var prepared = new SortedSet<string>(StringComparer.Ordinal);
        var pits = new List<Vec2>();
        var positions = Snapshot.Agents.ToDictionary(a => a.Id, a => a.Position.Xy, StringComparer.Ordinal);
        var sides = Snapshot.Agents.ToDictionary(a => a.Id, a => a.Side, StringComparer.Ordinal);
        DrawSectors(sides);
        // Each fighter's share of rounds left: the rounds it was placed with, less those it fired so far.
        var carried = new Dictionary<string, int>(StringComparer.Ordinal);
        var fired = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var e in _events)
        {
            if (e.Time > time)
            {
                break;
            }

            if (e is AgentPlaced { Rounds: { } placedWith })
            {
                carried[e.AgentId] = placedWith;
            }

            var rounds = e switch { ShotFired s => s.Rounds, DirectionFired d => d.Rounds, _ => 0 };
            if (rounds > 0)
            {
                fired[e.AgentId] = fired.GetValueOrDefault(e.AgentId) + rounds;
            }

            switch (e)
            {
                case PathPlanned path:
                    routes[e.AgentId] = path.Waypoints;
                    break;
                case AgentPlaced placed:
                    trails[e.AgentId] = [_mapper.ToScreen(placed.Position.Xy)];
                    break;
                case AgentMoved moved when trails.TryGetValue(e.AgentId, out var trail):
                    trail.Add(_mapper.ToScreen(moved.Position.Xy));
                    break;
                case PermissionRequested request:
                    requests.Add((request.AgentId, request.BoundaryId, request.At, "?"));
                    break;
                case PermissionAnswered answered:
                    Settle(requests, answered.AgentId, answered.BoundaryId, answered.Answer.ToString());
                    break;
                case PermissionTimedOut timedOut:
                    Settle(requests, timedOut.AgentId, timedOut.BoundaryId, "no answer");
                    break;
                case ShotFired shot when time - e.Time <= ShotVisibleSeconds &&
                                         positions.TryGetValue(shot.AgentId, out var from) &&
                                         positions.TryGetValue(shot.TargetId, out var to):
                    DrawLine(_mapper.ToScreen(from), _mapper.ToScreen(to), shot.Hit ? Colors.Red : new Color(0.3f, 0.3f, 0.3f), 2f);
                    break;
                case DirectionFired burst when time - e.Time <= ShotVisibleSeconds && positions.TryGetValue(burst.AgentId, out var gunner):
                    // Fire at a point, not at a unit (backlog 0016): dashed, in amber, with a ring where the burst lands.
                    var aim = _mapper.ToScreen(burst.AimPoint);
                    DrawDashedLine(_mapper.ToScreen(gunner), aim, DirectionFireColor, 2f, 8f);
                    DrawArc(aim, 5f, 0, Mathf.Tau, 16, DirectionFireColor, 2f);
                    break;
                case EnemySpotted spotted when time - e.Time <= SightingVisibleSeconds && positions.TryGetValue(e.AgentId, out var eye):
                    DrawDashedLine(_mapper.ToScreen(eye), _mapper.ToScreen(spotted.EnemyPosition), SideColor(sides.GetValueOrDefault(e.AgentId)), 1.5f, 6f);
                    break;
                case SpotReported report when time - e.Time <= SightingVisibleSeconds && positions.TryGetValue(e.AgentId, out var speaker):
                    DrawArc(_mapper.ToScreen(speaker), _mapper.ToScreenLength(_voiceMeters), 0, Mathf.Tau, 48,
                        SideColor(sides.GetValueOrDefault(e.AgentId)) with { A = 0.6f }, 1.5f);
                    break;
                case SquadDefenceAssigned assigned:
                    defences[assigned.SquadId] = (assigned, null);
                    if (assigned.Kind == PositionKind.Primary)
                    {
                        // A primary placement after the squad remembered positions is a new order: those are forgotten.
                        primaries[assigned.SquadId] = (assigned, null);
                        remembered.Remove(assigned.SquadId);
                        prepared.Remove(assigned.SquadId);
                    }

                    break;
                case SquadDefenceReady ready when defences.TryGetValue(ready.SquadId, out var defence):
                    defences[ready.SquadId] = (defence.Assigned, ready);
                    if (defence.Assigned.Kind == PositionKind.Primary)
                    {
                        primaries[ready.SquadId] = (defence.Assigned, ready);
                    }

                    break;
                case SquadPositionsRemembered rememberedNow:
                    if (!remembered.TryGetValue(rememberedNow.SquadId, out var kinds))
                    {
                        remembered[rememberedNow.SquadId] = kinds = [];
                    }

                    kinds[rememberedNow.Kind] = rememberedNow;
                    break;
                case SquadDefencePrepared done:
                    prepared.Add(done.SquadId);
                    break;
                case CommandIssued { Command: ReturnToPositionsCommand } back when primaries.TryGetValue(back.SquadId, out var primary):
                    // The squad goes back to its primary positions after a rehearsal (backlog 0013): show that placement again.
                    defences[back.SquadId] = primary;
                    break;
                case PitDug dug:
                    pits.Add(dug.Position);
                    break;
                case CasualtyOccurred casualty:
                    var c = _mapper.ToScreen(casualty.Position);
                    DrawLine(c - new Vector2(6, 6), c + new Vector2(6, 6), Colors.DarkRed, 2.5f);
                    DrawLine(c - new Vector2(6, -6), c + new Vector2(6, -6), Colors.DarkRed, 2.5f);
                    break;
                default:
                    break;
            }
        }

        foreach (var (squadId, defence) in defences)
        {
            var kinds = remembered.TryGetValue(squadId, out var sets) ? sets.Keys.ToList() : [];
            DrawDefence(defence.Assigned, defence.Ready, kinds, prepared.Contains(squadId), SideColor(sides.GetValueOrDefault(defence.Assigned.AgentId)), font);
        }

        foreach (var (_, sets) in remembered)
        {
            foreach (var (_, set) in sets)
            {
                DrawRemembered(set, SideColor(sides.GetValueOrDefault(set.AgentId)), font);
            }
        }

        var pitRadius = Math.Max(_mapper.ToScreenLength(PitMeters), PitMinPixels) / 2;
        foreach (var pit in pits)
        {
            DrawArc(_mapper.ToScreen(pit), pitRadius, 0, Mathf.Tau, 32, PitColor, 2f);
        }

        foreach (var request in requests)
        {
            var at = _mapper.ToScreen(request.At);
            var color = request.State switch
            {
                "?" => new Color(1f, 0.55f, 0f),
                nameof(LeaderAnswer.Grant) => new Color(0.1f, 0.6f, 0.2f),
                _ => new Color(0.8f, 0.1f, 0.1f),
            };
            DrawCircle(at, 7f, color);
            DrawString(font, at + new Vector2(9, -6), $"permission {request.BoundaryId}: {request.State}", fontSize: 12, modulate: Colors.Black);
        }

        foreach (var (_, route) in routes)
        {
            DrawDashedLine(route, new Color(0.1f, 0.2f, 0.7f, 0.85f));
        }

        foreach (var (_, trail) in trails.Where(t => t.Value.Count > 1))
        {
            DrawPolyline([.. trail], new Color(0.1f, 0.1f, 0.1f, 0.8f), 2f);
        }

        DrawKnownEnemies(sides, font);
        var watches = Snapshot.Watches.ToDictionary(w => w.AgentId, StringComparer.Ordinal);
        foreach (var agent in Snapshot.Agents)
        {
            DrawAgent(agent, watches.GetValueOrDefault(agent.Id), font);
            if (agent.Health != Health.OutOfAction && carried.TryGetValue(agent.Id, out var placedRounds) && placedRounds > 0)
            {
                var left = Math.Max(0, placedRounds - fired.GetValueOrDefault(agent.Id)) * 100.0 / placedRounds;
                var color = left < 20 ? new Color(0.8f, 0f, 0f) : left < 50 ? new Color(0.75f, 0.45f, 0f) : new Color(0f, 0.45f, 0f);
                DrawString(font, _mapper.ToScreen(agent.Position.Xy) + new Vector2(9, 16),
                    string.Create(CultureInfo.InvariantCulture, $"{left:0}%"), fontSize: 11, modulate: color);
            }
        }

        DrawSquadLeaders(font);
    }

    /// <summary>
    /// A squad's defence of an area (backlog 0009), from its leader's latest assignment: the ground the leader looked at
    /// as a dashed box (the extent of the ordered area across and along the threat direction, known from the places it
    /// estimated), the place it chose as a tinted box with the team slices and their names, a shield at the area's centre,
    /// and an arrow from the place's front toward the threat. Under the shield: the leader's estimate and, once it has
    /// reconsidered, what the squad achieved. A log from before the place was recorded shows the shield, the arrow and
    /// the slices' line only. While the squad rehearses exchange or backup positions (backlog 0013) the label names them,
    /// and once it has remembered positions a second line lists which, headed "prepared" once the squad is ready to defend.
    /// </summary>
    private void DrawDefence(SquadDefenceAssigned assigned, SquadDefenceReady? ready, List<PositionKind> remembered, bool prepared, Color color, Font font)
    {
        var forward = assigned.Threat.Centre.Normalized();
        var left = new Vec2(-forward.Y, forward.X);
        Vector2 At(double across, double along) => _mapper.ToScreen(assigned.Centre + (left * across) + (forward * along));
        Vector2[] Box(double from, double to, double back, double front) =>
            [At(to, front), At(from, front), At(from, back), At(to, back), At(to, front)];

        var centre = _mapper.ToScreen(assigned.Centre);
        double arrowFrom = 0;
        if (assigned.Place is { } place)
        {
            // The ordered area's extent: every candidate place lies in it, and the outermost touch its edges.
            var all = (assigned.Alternatives ?? []).Select(a => a.Place).Append(place).ToList();
            var area = Box(all.Min(p => p.FromMeters), all.Max(p => p.ToMeters), all.Min(p => p.BackMeters), all.Max(p => p.FrontMeters));
            for (var i = 1; i < area.Length; i++)
            {
                DrawDashedLine(area[i - 1], area[i], color with { A = 0.9f }, 2f, 10f);
            }

            DrawString(font, area[0] + new Vector2(4, 14), "defence area", fontSize: 12, modulate: color);
            var chosen = Box(place.FromMeters, place.ToMeters, place.BackMeters, place.FrontMeters);
            DrawColoredPolygon(chosen[..4], color with { A = 0.12f });
            DrawPolyline(chosen, color, 2.5f);
            foreach (var slice in assigned.Slices)
            {
                DrawLine(At(slice.FromMeters, place.BackMeters), At(slice.FromMeters, place.FrontMeters), color with { A = 0.7f }, 1.5f);
                DrawString(font, At((slice.FromMeters + slice.ToMeters) / 2, place.BackMeters) + new Vector2(-14, 14), slice.Team, fontSize: 11, modulate: color);
            }

            arrowFrom = place.FrontMeters;
        }
        else if (assigned.Slices.Count > 0)
        {
            DrawLine(At(assigned.Slices.Min(s => s.FromMeters), 0), At(assigned.Slices.Max(s => s.ToMeters), 0), color, 2.5f);
        }

        // The threat: an arrow from the front of the place.
        var tail = At(assigned.Place is null ? 0 : (assigned.Place.FromMeters + assigned.Place.ToMeters) / 2, arrowFrom);
        var ahead = (_mapper.ToScreen(assigned.Centre + forward) - centre).Normalized();
        var tip = tail + (ahead * 46);
        var side = new Vector2(-ahead.Y, ahead.X);
        DrawLine(tail, tip, color, 3f);
        DrawColoredPolygon([tip + (ahead * 10), tip + (side * 6), tip - (side * 6)], color);
        DrawString(font, tip + (ahead * 14) + new Vector2(-18, 4), "threat", fontSize: 12, modulate: color);

        // The icon: a shield at the area's centre.
        Vector2[] shield =
        [
            centre + new Vector2(-9, -11), centre + new Vector2(9, -11), centre + new Vector2(9, 1), centre + new Vector2(0, 12),
            centre + new Vector2(-9, 1),
        ];
        DrawColoredPolygon(shield, Colors.White with { A = 0.85f });
        DrawPolyline([.. shield, shield[0]], color, 2.5f);
        DrawLine(centre + new Vector2(0, -11), centre + new Vector2(0, 12), color, 1.5f);
        DrawLine(centre + new Vector2(-9, -3), centre + new Vector2(9, -3), color, 1.5f);
        var what = assigned.Kind == PositionKind.Primary ? "defend" : $"rehearse {ReplayHost.PositionWords(assigned.Kind)}";
        var label = assigned.Estimate is { } estimate
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{what}: estimate {estimate.Total:0.00}")
            : what;
        if (ready is not null && ready.Place == assigned.Place)
        {
            label += string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $", achieved {ready.Score.Total:0.00} ({(ready.GoodEnough ? "good enough" : "not good enough")})");
        }

        DrawString(font, centre + new Vector2(13, 5), label, fontSize: 12, modulate: Colors.Black);
        if (remembered.Count > 0)
        {
            DrawString(font, centre + new Vector2(13, 20), $"{(prepared ? "prepared" : "remembered")}: {string.Join(", ", remembered.Select(Letter))}", fontSize: 12, modulate: Colors.Black);
        }
    }

    /// <summary>
    /// The positions a squad's members were told to remember (backlog 0013): a small ring with a letter at each member's
    /// spot (<see cref="Letter"/>) and a tick toward the middle of the sector it watched there.
    /// </summary>
    private void DrawRemembered(SquadPositionsRemembered remembered, Color color, Font font)
    {
        var letter = Letter(remembered.Kind);
        foreach (var member in remembered.Members)
        {
            var at = _mapper.ToScreen(member.Spot);
            var facing = (_mapper.ToScreen(member.Spot + member.Sector.Centre.Normalized()) - at).Normalized();
            DrawArc(at, 6f, 0, Mathf.Tau, 16, color with { A = 0.85f }, 1.5f);
            DrawLine(at + (facing * 6f), at + (facing * 12f), color with { A = 0.85f }, 1.5f);
            DrawString(font, at + new Vector2(-3.5f, 3.5f), letter, fontSize: 9, modulate: color);
        }
    }

    /// <summary>The letter a kind of remembered position is marked with: P primary, L and R left and right exchange, B backup.</summary>
    private static string Letter(PositionKind kind) => kind switch
    {
        PositionKind.Primary => "P",
        PositionKind.LeftExchange => "L",
        PositionKind.RightExchange => "R",
        PositionKind.Backup => "B",
        _ => "?",
    };

    /// <summary>
    /// Each squad's leader gets a second ring, and the squad's id and formation are written next to it (backlog 0004 S2d):
    /// <c>blue: wedge</c>, or <c>blue: halted</c> while the squad is halted on a spotted enemy.
    /// </summary>
    private void DrawSquadLeaders(Font font)
    {
        var agents = Snapshot!.Agents.ToDictionary(a => a.Id, StringComparer.Ordinal);
        foreach (var squad in Snapshot.Squads)
        {
            if (squad.LeaderId is not { } leaderId || !agents.TryGetValue(leaderId, out var leader))
            {
                continue;
            }

            var at = _mapper.ToScreen(leader.Position.Xy);
            var color = SideColor(leader.Side);
            DrawArc(at, 10f, 0, Mathf.Tau, 32, color, 2f);
            var state = squad.Halted ? "halted" : squad.Formation.ToString().ToLowerInvariant();
            DrawString(font, at + new Vector2(12, -10), $"{squad.Id}: {state}", fontSize: 12, modulate: color);
        }
    }

    private static Color SideColor(Side? side) => side switch
    {
        Side.Blue => BlueSide,
        Side.Red => RedSide,
        _ => NoSide,
    };

    /// <summary>Each agent's watch sectors as translucent wedges in its side's colour.</summary>
    private void DrawSectors(Dictionary<string, Side?> sides)
    {
        var radius = _mapper.ToScreenLength(SectorMeters);
        var agents = Snapshot!.Agents.ToDictionary(a => a.Id, StringComparer.Ordinal);
        foreach (var watch in Snapshot.Watches)
        {
            if (!agents.TryGetValue(watch.AgentId, out var agent) || agent.Health == Health.OutOfAction)
            {
                continue;
            }

            var at = _mapper.ToScreen(agent.Position.Xy);
            var color = SideColor(sides.GetValueOrDefault(watch.AgentId)) with { A = 0.13f };
            foreach (var sector in watch.Sectors)
            {
                var centre = ScreenAngle(at, agent.Position.Xy, sector.Centre);
                var half = Mathf.DegToRad((float)sector.WidthDegrees / 2);
                var points = new List<Vector2> { at };
                for (var i = 0; i <= 16; i++)
                {
                    var angle = centre - half + (2 * half * i / 16);
                    points.Add(at + (new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius));
                }

                DrawColoredPolygon([.. points], color);
            }
        }
    }

    /// <summary>The screen angle of a map direction seen from an agent (the map's Y axis points the other way on screen).</summary>
    private float ScreenAngle(Vector2 at, Vec2 position, Vec2 direction)
    {
        var ahead = _mapper.ToScreen(position + direction) - at;
        return Mathf.Atan2(ahead.Y, ahead.X);
    }

    /// <summary>
    /// What each agent believes about each enemy (backlog 0015), drawn only when <see cref="Beliefs"/> is not
    /// <see cref="BeliefView.Off"/>: one marker per belief, shared by agents that believe the same thing, its shape
    /// giving the source (<see cref="BeliefMarkers"/>). A believed position with a radius gets a circle of that radius (its
    /// size at the last refresh; the log does not carry the growth rate). In <see cref="BeliefView.WithTruth"/> a dotted
    /// line runs from each belief that is not observed to where the enemy is. Beliefs whose markers lie close together
    /// share one label block above them, a heading per enemy and a line per belief (its shape, source, age and holders),
    /// so their labels do not overlap.
    /// </summary>
    private void DrawKnownEnemies(Dictionary<string, Side?> sides, Font font)
    {
        if (Beliefs == BeliefView.Off)
        {
            return;
        }

        var truth = Snapshot!.Agents.Where(a => a.Health != Health.OutOfAction)
            .ToDictionary(a => a.Id, a => a.Position.Xy, StringComparer.Ordinal);
        var shared = new SortedDictionary<string, (KnownEnemySnapshot Contact, List<string> Holders)>(StringComparer.Ordinal);
        foreach (var known in Snapshot.KnownEnemies)
        {
            var key = string.Create(CultureInfo.InvariantCulture,
                $"{sides.GetValueOrDefault(known.AgentId)}|{known.EnemyId}|{known.Source}|{known.Position.X:0.0}|{known.Position.Y:0.0}|{known.TimeSeconds:0.0}");
            if (!shared.TryGetValue(key, out var entry))
            {
                shared[key] = entry = (known, []);
            }

            entry.Holders.Add(known.AgentId);
        }

        // Markers first, then the label blocks on top of every marker.
        var clusters = new List<(Vector2 Anchor, List<(KnownEnemySnapshot Contact, List<string> Holders, Color Color)> Beliefs)>();
        foreach (var (contact, holders) in shared.Values)
        {
            var at = _mapper.ToScreen(contact.Position);
            var color = SideColor(sides.GetValueOrDefault(contact.AgentId));
            if (Beliefs == BeliefView.WithTruth && contact.Source != ContactSource.Observed && truth.TryGetValue(contact.EnemyId, out var actual))
            {
                DrawDashedLine(at, _mapper.ToScreen(actual), new Color(0.2f, 0.2f, 0.2f, 0.7f), 1f, 3f);
            }

            if (contact.Radius is > 0 and var radius)
            {
                DrawArc(at, _mapper.ToScreenLength(radius), 0, Mathf.Tau, 48, color with { A = 0.5f }, 1f);
            }

            BeliefMarkers.Draw(this, at, contact.Source, color, 8f);
            var cluster = clusters.FindIndex(c => c.Anchor.DistanceTo(at) <= LabelClusterDistance);
            if (cluster < 0)
            {
                clusters.Add((at, [(contact, holders, color)]));
            }
            else
            {
                var (anchor, beliefs) = clusters[cluster];
                beliefs.Add((contact, holders, color));
                clusters[cluster] = (new Vector2(Math.Max(anchor.X, at.X), Math.Min(anchor.Y, at.Y)), beliefs);
            }
        }

        foreach (var (anchor, beliefs) in clusters)
        {
            DrawLabelBlock(anchor, beliefs, font);
        }
    }

    /// <summary>
    /// One label block for beliefs whose markers lie close together, its last line just above and right of
    /// <paramref name="anchor"/>, the north-east corner of their markers.
    /// </summary>
    private void DrawLabelBlock(Vector2 anchor, List<(KnownEnemySnapshot Contact, List<string> Holders, Color Color)> beliefs, Font font)
    {
        const int FontSize = 10;
        const float LineHeight = 12f;
        var lines = new List<(string Text, Color Color, ContactSource? Shape)>();
        foreach (var enemy in beliefs.GroupBy(b => b.Contact.EnemyId, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            lines.Add(($"? {enemy.Key}", enemy.First().Color, null));
            foreach (var (contact, holders, color) in enemy.OrderBy(b => b.Contact.Source))
            {
                var age = contact.TimeSeconds is { } t && contact.Source != ContactSource.Observed
                    ? string.Create(CultureInfo.InvariantCulture, $" {Snapshot!.TimeSeconds - t:0} s")
                    : string.Empty;
                lines.Add(($"{SourceWord(contact.Source)}{age}: {string.Join(", ", holders)}", color, contact.Source ?? ContactSource.Observed));
            }
        }

        var origin = anchor + new Vector2(12, -12 - (LineHeight * (lines.Count - 1)));
        for (var i = 0; i < lines.Count; i++)
        {
            var (text, color, shape) = lines[i];
            var textAt = origin + new Vector2(0, LineHeight * i);
            if (shape is { } source)
            {
                BeliefMarkers.Draw(this, textAt + new Vector2(5, -4), source, color, 3.5f);
                textAt += new Vector2(13, 0);
            }

            DrawStringOutline(font, textAt, text, fontSize: FontSize, size: 3, modulate: Colors.White);
            DrawString(font, textAt, text, fontSize: FontSize, modulate: color);
        }
    }

    private static string SourceWord(ContactSource? source) => source switch
    {
        ContactSource.Observed => "seen",
        ContactSource.LastSeen => "last seen",
        ContactSource.Reported => "reported",
        ContactSource.FiredUpon => "fired upon",
        _ => string.Empty,
    };

    private static void Settle(List<(string AgentId, string BoundaryId, Vec2 At, string State)> requests, string agentId, string boundaryId, string state)
    {
        var index = requests.FindLastIndex(r => r.AgentId == agentId && r.BoundaryId == boundaryId && r.State == "?");
        if (index >= 0)
        {
            requests[index] = requests[index] with { State = state };
        }
    }

    private void DrawCorridor()
    {
        if (_corridor is null || _corridor.Centerline.Count < 2)
        {
            return;
        }

        Vector2[] line = [.. _corridor.Centerline.Select(_mapper.ToScreen)];
        DrawPolyline(line, new Color(1f, 0.85f, 0.2f, 0.18f), _mapper.ToScreenLength(2 * _corridor.OuterLimit));
        DrawPolyline(line, new Color(1f, 0.85f, 0.2f, 0.25f), _mapper.ToScreenLength(_corridor.Width));
        DrawDashedLine(_corridor.Centerline, new Color(0.6f, 0.45f, 0f, 0.9f));

        foreach (var boundary in _corridor.HardBoundaries.Where(b => b.Line.Count > 1))
        {
            DrawPolyline([.. boundary.Line.Select(_mapper.ToScreen)], Colors.Red, 3f);
            DrawString(ThemeDB.FallbackFont, _mapper.ToScreen(boundary.Line[0]) + new Vector2(4, -4), boundary.Id, fontSize: 12, modulate: Colors.DarkRed);
        }
    }

    private void DrawCliffs()
    {
        foreach (var cliff in _world.Cliffs.Where(c => c.Count > 1))
        {
            DrawPolyline([.. cliff.Select(_mapper.ToScreen)], new Color(0.35f, 0.18f, 0.08f), 2f);
        }
    }

    private void DrawDashedLine(IReadOnlyList<Vec2> points, Color color)
    {
        for (var i = 1; i < points.Count; i++)
        {
            DrawDashedLine(_mapper.ToScreen(points[i - 1]), _mapper.ToScreen(points[i]), color, 2f, 8f);
        }
    }

    /// <summary>
    /// An agent as a dot in its side's colour: smaller the lower its posture, ringed orange when pinned, red when wounded
    /// and yellow when suppressed; grey with a cross when out of action. A short line shows where it watches, and a small
    /// mark above it that it watches the air.
    /// </summary>
    private void DrawAgent(AgentSnapshot agent, WatchSnapshot? watch, Font font)
    {
        var at = _mapper.ToScreen(agent.Position.Xy);
        var radius = agent.Posture switch
        {
            Posture.Prone => 4f,
            Posture.Crouching => 5f,
            Posture.Standing => 6f,
            _ => 6f,
        };
        if (agent.Health == Health.OutOfAction)
        {
            DrawCircle(at, radius, NoSide);
            DrawLine(at - new Vector2(radius, radius), at + new Vector2(radius, radius), Colors.Black, 1.5f);
            DrawLine(at - new Vector2(radius, -radius), at + new Vector2(radius, -radius), Colors.Black, 1.5f);
            DrawString(font, at + new Vector2(radius + 3, 4), agent.Id, fontSize: 11, modulate: NoSide);
            return;
        }

        var color = SideColor(agent.Side);
        if (watch is not null)
        {
            var ahead = _mapper.ToScreen(agent.Position.Xy + (watch.Direction * (SectorMeters * 0.6))) - at;
            DrawLine(at, at + ahead, color, 1.5f);
            if (watch.WatchesAir)
            {
                DrawPolyline([at + new Vector2(-4, -radius - 3), at + new Vector2(0, -radius - 8), at + new Vector2(4, -radius - 3)], color, 1.5f);
            }
        }

        DrawCircle(at, radius, color);
        var ring = agent.Suppressed ? Colors.Yellow : agent.Health switch
        {
            Health.Pinned => new Color(1f, 0.6f, 0.1f),
            Health.Wounded => new Color(1f, 0.2f, 0.2f),
            Health.Unhurt or Health.OutOfAction => Colors.Black,
            _ => Colors.Black,
        };
        DrawArc(at, radius + 1, 0, Mathf.Tau, 24, ring, agent.Suppressed || agent.Health != Health.Unhurt ? 2.5f : 1f);
        DrawString(font, at + new Vector2(radius + 3, 4), agent.Id, fontSize: 11, modulate: Colors.Black);
    }
}

/// <summary>How much of what agents believe about enemies the replay draws (backlog 0015). Off by default.</summary>
public enum BeliefView
{
    /// <summary>No beliefs: the replay as it was before beliefs were drawn per agent. The default.</summary>
    Off,

    /// <summary>Every belief, and a dotted line from each belief that is not observed to where the enemy is.</summary>
    WithTruth,

    /// <summary>Every belief, without the truth.</summary>
    BeliefsOnly,
}

/// <summary>The shapes that mark a belief by its source (backlog 0015), shared by the map and the legend.</summary>
internal static class BeliefMarkers
{
    /// <summary>
    /// Draws the marker of <paramref name="source"/> centred on <paramref name="at"/>, <paramref name="size"/> from centre
    /// to edge: a diamond observed (or unknown), a square last seen, a triangle reported, a cross fired upon.
    /// </summary>
    public static void Draw(CanvasItem canvas, Vector2 at, ContactSource? source, Color color, float size)
    {
        var s = size;
        var width = size >= 6 ? 1.5f : 1.2f;
        switch (source)
        {
            case ContactSource.LastSeen:
                canvas.DrawPolyline([at + new Vector2(-s, -s), at + new Vector2(s, -s), at + new Vector2(s, s), at + new Vector2(-s, s), at + new Vector2(-s, -s)], color, width);
                break;
            case ContactSource.Reported:
                canvas.DrawPolyline([at + new Vector2(0, -s), at + new Vector2(s, s), at + new Vector2(-s, s), at + new Vector2(0, -s)], color, width);
                break;
            case ContactSource.FiredUpon:
                canvas.DrawLine(at - new Vector2(s, s), at + new Vector2(s, s), color, width + 0.5f);
                canvas.DrawLine(at - new Vector2(s, -s), at + new Vector2(s, -s), color, width + 0.5f);
                break;
            default:
                canvas.DrawPolyline([at + new Vector2(0, -s), at + new Vector2(s, 0), at + new Vector2(0, s), at + new Vector2(-s, 0), at + new Vector2(0, -s)], color, width);
                break;
        }
    }
}

/// <summary>
/// A key to the belief markers in the corner of the replay (backlog 0015), shown only while beliefs are drawn: which
/// <see cref="BeliefView"/> is on, how to change it, and what each shape, the circle and the dotted line mean.
/// </summary>
public partial class BeliefLegend : Control
{
    private static readonly (ContactSource Source, string Text)[] Shapes =
    [
        (ContactSource.Observed, "seen now"),
        (ContactSource.LastSeen, "last seen (where it was)"),
        (ContactSource.Reported, "reported by a squad mate"),
        (ContactSource.FiredUpon, "fired upon (with error)"),
    ];

    /// <summary>The view the replay draws; the heading names it.</summary>
    public BeliefView View { get; set; } = BeliefView.Off;

    /// <summary>The legend's size: the heading, four shapes, the circle and the dotted line.</summary>
    public static Vector2 LegendSize => new(260, 128);

    /// <inheritdoc />
    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        var ink = new Color(0.15f, 0.15f, 0.15f);
        DrawRect(new Rect2(Vector2.Zero, LegendSize), new Color(1f, 1f, 1f, 0.85f));
        DrawRect(new Rect2(Vector2.Zero, LegendSize), ink, filled: false, width: 1f);
        var heading = View == BeliefView.BeliefsOnly ? "Beliefs: shown, truth hidden" : "Beliefs: shown with truth";
        DrawString(font, new Vector2(8, 18), $"{heading}   (b)", fontSize: 13, modulate: Colors.Black);
        var y = 36f;
        foreach (var (source, text) in Shapes)
        {
            BeliefMarkers.Draw(this, new Vector2(18, y - 4), source, ink, 5f);
            DrawString(font, new Vector2(32, y), text, fontSize: 11, modulate: ink);
            y += 15;
        }

        DrawArc(new Vector2(18, y - 4), 6, 0, Mathf.Tau, 24, ink with { A = 0.5f }, 1f);
        DrawString(font, new Vector2(32, y), "radius at the last update", fontSize: 11, modulate: ink);
        y += 15;
        var truth = View == BeliefView.WithTruth ? 1f : 0.35f;
        DrawDashedLine(new Vector2(10, y - 4), new Vector2(26, y - 4), ink with { A = 0.7f * truth }, 1f, 3f);
        DrawString(font, new Vector2(32, y), "to where the enemy really is", fontSize: 11, modulate: ink with { A = truth });
    }
}
