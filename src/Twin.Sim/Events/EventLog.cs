using System.Globalization;
using System.Text;
using System.Text.Json;
using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Events;

/// <summary>
/// The event log as JSON Lines: one event per line, <c>{"v":1,"type":"AgentMoved","time":0.5,"agent":"alpha",...}</c>.
/// Points are arrays <c>[x, y]</c> or <c>[x, y, z]</c> in local meters. Numbers are written in their shortest
/// round-trip form, so the same events always give the same bytes and reading them back gives the same values.
/// </summary>
public static class EventLog
{
    /// <summary>Schema version written in every line.</summary>
    public const int SchemaVersion = 1;

    /// <summary>Writes events as JSON Lines, each line ending in \n.</summary>
    /// <exception cref="ArgumentException">An event is of an unknown type or holds a number that is not finite.</exception>
    public static string ToJsonLines(IReadOnlyList<SimEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var text = new StringBuilder();
        using var buffer = new MemoryStream();
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            buffer.SetLength(0);
            try
            {
                using var writer = new Utf8JsonWriter(buffer);
                Write(writer, e);
            }
            catch (ArgumentException inner)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Cannot write event {i} ({e.GetType().Name}, agent {e.AgentId}): {inner.Message}"),
                    nameof(events),
                    inner);
            }

            text.Append(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length)).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Reads events written by <see cref="ToJsonLines"/>.</summary>
    /// <exception cref="InvalidDataException">A line is not a known event of this schema version.</exception>
    public static IReadOnlyList<SimEvent> FromJsonLines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var events = new List<SimEvent>();
        foreach (var line in text.Split('\n'))
        {
            if (line.Length == 0)
            {
                continue;
            }

            try
            {
                using var json = JsonDocument.Parse(line.TrimEnd('\r'));
                events.Add(Read(json.RootElement));
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or ArgumentException or FormatException or InvalidOperationException
                or IndexOutOfRangeException)
            {
                throw new InvalidDataException($"Invalid event log line {events.Count + 1}: {e.Message}", e);
            }
        }

        return events;
    }

    private static void Write(Utf8JsonWriter w, SimEvent e)
    {
        w.WriteStartObject();
        w.WriteNumber("v", SchemaVersion);
        w.WriteString("type", TagOf(e));
        w.WriteNumber("time", Finite(e.Time, "time"));
        w.WriteString("agent", e.AgentId);
        switch (e)
        {
            case RunStarted run:
                // A decimal string: a JSON number above 2^53 is not exact in JavaScript (backlog 0022, criterion 9).
                w.WriteString("seed", run.Seed.ToString(CultureInfo.InvariantCulture));
                w.WriteNumber("tickRateHz", run.TickRateHz);
                w.WriteString("terrain", run.Terrain);
                w.WriteString("scenario", run.Scenario);
                w.WriteString("variant", run.Variant);
                w.WriteString("engineVersion", run.EngineVersion);
                w.WriteString("commit", run.Commit);
                break;
            case AgentPlaced placed:
                WritePoint(w, "position", placed.Position);
                if (placed.Side is { } side)
                {
                    w.WriteString("side", side.ToString());
                }

                break;
            case WatchChanged watch:
                WritePoint(w, "direction", watch.Direction);
                w.WriteStartArray("sectors");
                foreach (var sector in watch.Sectors)
                {
                    w.WriteStartArray();
                    w.WriteNumberValue(Finite(sector.Centre.X, "sectors"));
                    w.WriteNumberValue(Finite(sector.Centre.Y, "sectors"));
                    w.WriteNumberValue(Finite(sector.WidthDegrees, "sectors"));
                    w.WriteEndArray();
                }

                w.WriteEndArray();
                w.WriteBoolean("air", watch.WatchesAir);
                break;
            case AgentMoved moved:
                WritePoint(w, "position", moved.Position);
                break;
            case ActivityChanged changed:
                w.WriteString("activity", changed.Activity.ToString());
                break;
            case PathPlanned planned:
                w.WriteStartArray("waypoints");
                foreach (var p in planned.Waypoints)
                {
                    WritePointValue(w, "waypoints", p);
                }

                w.WriteEndArray();
                w.WriteNumber("cost", Finite(planned.CostSeconds, "cost"));
                break;
            case PermissionRequested requested:
                w.WriteString("boundary", requested.BoundaryId);
                WritePoint(w, "at", requested.At);
                break;
            case PermissionAnswered answered:
                w.WriteString("boundary", answered.BoundaryId);
                w.WriteString("answer", answered.Answer.ToString());
                break;
            case PermissionTimedOut timedOut:
                w.WriteString("boundary", timedOut.BoundaryId);
                break;
            case ExposedBoundRequested:
                break;
            case BoundImpossible impossible:
                w.WriteString("team", impossible.Team);
                break;
            case SquadCannotMoveReported:
                break;
            case ExposedBoundAnswered exposedAnswered:
                w.WriteString("answer", exposedAnswered.Answer.ToString());
                break;
            case Arrived arrived:
                WritePoint(w, "position", arrived.Position);
                break;
            case Blocked blocked:
                w.WriteString("reason", blocked.Reason);
                break;
            case ShotFired shot:
                w.WriteString("target", shot.TargetId);
                w.WriteBoolean("hit", shot.Hit);
                w.WriteString("mode", shot.Mode.ToString());
                w.WriteNumber("rounds", shot.Rounds);
                break;
            case DirectionFired direction:
                WritePoint(w, "aimPoint", direction.AimPoint);
                w.WriteNumber("rounds", direction.Rounds);
                break;
            case OrderRejected rejected:
                w.WriteString("order", rejected.Order);
                w.WriteString("reason", rejected.Reason.ToString());
                w.WriteString("text", rejected.Text);
                break;
            case ShotHeard heard:
                w.WriteString("shooter", heard.ShooterId);
                WritePoint(w, "shooterPosition", heard.ShooterPosition);
                if (heard.WeaponClass != WeaponClass.Rifle)
                {
                    w.WriteString("weaponClass", heard.WeaponClass.ToString());
                }

                break;
            case HealthChanged health:
                w.WriteString("health", health.Health.ToString());
                break;
            case CasualtyOccurred casualty:
                WritePoint(w, "position", casualty.Position);
                w.WriteString("health", casualty.Health.ToString());
                break;
            case SuppressionStarted suppression:
                w.WriteBoolean("heavy", suppression.Heavy);
                break;
            case SuppressionEnded:
                break;
            case PostureChanged posture:
                w.WriteString("posture", posture.Posture.ToString());
                break;
            case SquadFormed formed:
                w.WriteString("squad", formed.SquadId);
                WriteStrings(w, "teams", formed.Teams);
                WriteStrings(w, "teamLeaders", formed.TeamLeaderIds);
                w.WriteString("formation", formed.Formation.ToString());
                break;
            case FormationChanged formation:
                w.WriteString("squad", formation.SquadId);
                w.WriteString("formation", formation.Formation.ToString());
                break;
            case OrderRequested requested:
                w.WriteString("squad", requested.SquadId);
                break;
            case OrderRepeated repeated:
                w.WriteString("squad", repeated.SquadId);
                break;
            case EdgeDeployed deployed:
                w.WriteString("squad", deployed.SquadId);
                break;
            case EnemyEstimateChanged estimate:
                w.WriteString("squad", estimate.SquadId);
                w.WriteNumber("fighters", estimate.Fighters);
                w.WriteBoolean("heavyMachineGun", estimate.HeavyMachineGun);
                break;
            case CommandIssued issued:
                w.WriteString("squad", issued.SquadId);
                w.WriteNumber("commandId", issued.CommandId);
                w.WriteString("command", issued.Command);
                break;
            case CommandReceived received:
                w.WriteNumber("commandId", received.CommandId);
                break;
            case LeaderChanged leader:
                w.WriteString("squad", leader.SquadId);
                break;
            case TeamLeaderChanged teamLeader:
                w.WriteString("squad", teamLeader.SquadId);
                w.WriteString("team", teamLeader.Team);
                break;
            case ContactDrillStageChanged stage:
                w.WriteString("stage", stage.Stage.ToString());
                break;
            case ContactReported report:
                w.WriteString("attacker", report.AttackerId);
                WritePoint(w, "attackerPosition", report.AttackerPosition);
                if (report.Believed is { } believed)
                {
                    WritePoint(w, "believed", believed);
                }

                break;
            case EnemySpotted spotted:
                w.WriteString("enemy", spotted.EnemyId);
                WritePoint(w, "enemyPosition", spotted.EnemyPosition);
                break;
            case EnemyTracked tracked:
                w.WriteString("enemy", tracked.EnemyId);
                WritePoint(w, "enemyPosition", tracked.EnemyPosition);
                break;
            case ContactLost lost:
                w.WriteString("enemy", lost.EnemyId);
                break;
            case FiredUpon fired:
                w.WriteString("enemy", fired.EnemyId);
                WritePoint(w, "believed", fired.Believed);
                w.WriteNumber("radius", Finite(fired.Radius, "radius"));
                break;
            case ContactForgotten forgotten:
                w.WriteString("enemy", forgotten.EnemyId);
                break;
            case SpotReported spot:
                w.WriteString("enemy", spot.EnemyId);
                WritePoint(w, "enemyPosition", spot.EnemyPosition);
                w.WriteString("method", spot.Method.ToString());
                break;
            case SpotReceived received:
                w.WriteString("reporter", received.ReporterId);
                w.WriteString("enemy", received.EnemyId);
                WritePoint(w, "enemyPosition", received.EnemyPosition);
                if (received.Radius is { } radius)
                {
                    w.WriteNumber("radius", Finite(radius, "radius"));
                }

                if (received.Actual is { } actual)
                {
                    WritePoint(w, "actual", actual);
                }

                break;
            case SquadHalted halted:
                w.WriteString("squad", halted.SquadId);
                w.WriteString("enemy", halted.EnemyId);
                break;
            case SquadResumed resumed:
                w.WriteString("squad", resumed.SquadId);
                break;
            case CannotFireReported cannotFire:
                w.WriteString("leader", cannotFire.LeaderId);
                break;
            case TeamMoveRequested request:
                w.WriteString("team", request.Team);
                break;
            case TeamMoveAnswered answer:
                w.WriteString("team", answer.Team);
                w.WriteBoolean("granted", answer.Granted);
                break;
            case AdvanceEnded ended:
                w.WriteString("squad", ended.SquadId);
                w.WriteString("reason", ended.Reason.ToString());
                break;
            case PositionChosen chosen:
                WritePoint(w, "position", chosen.Position);
                WriteScore(w, "score", chosen.Score);
                w.WriteStartArray("alternatives");
                foreach (var alternative in chosen.Alternatives)
                {
                    w.WriteStartObject();
                    WritePoint(w, "position", alternative.Position);
                    WriteScore(w, "score", alternative.Score);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteBoolean("noCover", chosen.NoCoverAvailable);
                if (chosen.SpotsLooked is { } spots)
                {
                    w.WriteNumber("spotsLooked", spots);
                }

                if (chosen.SightLines is { } sightLines)
                {
                    w.WriteNumber("sightLines", sightLines);
                }

                break;
            case PositionNotFound notFound:
                w.WriteString("reason", notFound.Reason.ToString());
                break;
            case PositionImproved improved:
                WritePoint(w, "from", improved.From);
                WritePoint(w, "to", improved.To);
                WriteScore(w, "before", improved.Before);
                WriteScore(w, "after", improved.After);
                w.WriteNumber("threshold", Finite(improved.Threshold, "threshold"));
                break;
            case SquadDefenceAssigned assigned:
                w.WriteString("squad", assigned.SquadId);
                WritePoint(w, "centre", assigned.Centre);
                WriteSector(w, "threat", assigned.Threat);
                w.WriteStartArray("slices");
                foreach (var slice in assigned.Slices)
                {
                    w.WriteStartObject();
                    w.WriteString("team", slice.Team);
                    w.WriteNumber("from", Finite(slice.FromMeters, "from"));
                    w.WriteNumber("to", Finite(slice.ToMeters, "to"));
                    WriteSector(w, "sector", slice.Sector);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                if (assigned.Place is { } assignedPlace)
                {
                    WritePlace(w, assignedPlace);
                }

                if (assigned.Estimate is { } placeEstimate)
                {
                    WritePlaceScore(w, "estimate", placeEstimate);
                }

                if (assigned.Alternatives is { } otherPlaces)
                {
                    w.WriteStartArray("alternatives");
                    foreach (var other in otherPlaces)
                    {
                        w.WriteStartObject();
                        WritePlace(w, other.Place);
                        WritePlaceScore(w, "score", other.Score);
                        w.WriteEndObject();
                    }

                    w.WriteEndArray();
                }

                WriteKindIfNotPrimary(w, assigned.Kind);
                break;
            case SquadDefenceReady ready:
                w.WriteString("squad", ready.SquadId);
                WritePlace(w, ready.Place);
                WritePlaceScore(w, "score", ready.Score);
                w.WriteStartArray("members");
                foreach (var member in ready.Members)
                {
                    w.WriteStartObject();
                    w.WriteString("agent", member.AgentId);
                    w.WriteNumber("score", Finite(member.Score, "score"));
                    w.WriteNumber("sight", Finite(member.Sight, "sight"));
                    w.WriteNumber("weight", Finite(member.Weight, "weight"));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteBoolean("goodEnough", ready.GoodEnough);
                WriteKindIfNotPrimary(w, ready.Kind);
                break;
            case SquadPositionsRemembered remembered:
                w.WriteString("squad", remembered.SquadId);
                w.WriteString("kind", remembered.Kind.ToString());
                w.WriteStartArray("members");
                foreach (var member in remembered.Members)
                {
                    w.WriteStartObject();
                    w.WriteString("agent", member.AgentId);
                    WritePoint(w, "spot", member.Spot);
                    WriteSector(w, "sector", member.Sector);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                break;
            case SquadExchangeSkipped skipped:
                w.WriteString("squad", skipped.SquadId);
                w.WriteString("kind", skipped.Kind.ToString());
                w.WriteString("heldBy", skipped.HeldBy);
                break;
            case SquadDefencePrepared prepared:
                w.WriteString("squad", prepared.SquadId);
                w.WriteStartArray("kinds");
                foreach (var kind in prepared.Kinds)
                {
                    w.WriteStringValue(kind.ToString());
                }

                w.WriteEndArray();
                break;
            case PitDug pit:
                w.WriteString("pit", pit.PitId);
                WritePoint(w, "position", pit.Position);
                break;
            case TransmissionQueued queued:
                w.WriteNumber("messageId", queued.MessageId);
                w.WriteString("net", queued.Net);
                w.WriteString("kind", queued.Kind.ToString());
                break;
            case TransmissionStarted started:
                w.WriteNumber("messageId", started.MessageId);
                w.WriteString("net", started.Net);
                w.WriteString("kind", started.Kind.ToString());
                break;
            case TransmissionEnded ended:
                w.WriteNumber("messageId", ended.MessageId);
                break;
            case TransmissionReceived received:
                w.WriteNumber("messageId", received.MessageId);
                w.WriteString("sender", received.SenderId);
                break;
            case TransmissionCut cut:
                w.WriteNumber("messageId", cut.MessageId);
                break;
            case TransmissionMissed missed:
                w.WriteNumber("messageId", missed.MessageId);
                w.WriteString("sender", missed.SenderId);
                w.WriteString("reason", missed.Reason.ToString());
                break;
            case TransmissionRelayed relayed:
                w.WriteNumber("messageId", relayed.MessageId);
                w.WriteNumber("relayOf", relayed.RelayOfId);
                break;
            case TransmissionRefused refused:
                w.WriteString("kind", refused.Kind.ToString());
                w.WriteString("reason", refused.Reason.ToString());
                w.WriteString("text", refused.Text);
                break;
            case PlatoonOrderSent orderSent:
                w.WriteNumber("orderId", orderSent.OrderId);
                w.WriteString("squad", orderSent.SquadId);
                w.WriteString("order", orderSent.Order);
                break;
            case PlatoonOrderArrived orderArrived:
                w.WriteNumber("orderId", orderArrived.OrderId);
                w.WriteString("squad", orderArrived.SquadId);
                w.WriteString("sender", orderArrived.SenderId);
                w.WriteString("order", orderArrived.Order);
                break;
            case PlatoonOrderRefused orderRefused:
                w.WriteNumber("orderId", orderRefused.OrderId);
                w.WriteString("squad", orderRefused.SquadId);
                w.WriteString("reason", orderRefused.Reason.ToString());
                w.WriteString("text", orderRefused.Text);
                break;
            case PlatoonOrderLapsed orderLapsed:
                w.WriteNumber("orderId", orderLapsed.OrderId);
                w.WriteString("squad", orderLapsed.SquadId);
                w.WriteString("reason", orderLapsed.Reason.ToString());
                break;
            case OrderReported orderReported:
                w.WriteNumber("orderId", orderReported.OrderId);
                w.WriteString("squad", orderReported.SquadId);
                w.WriteString("stage", orderReported.Stage.ToString());
                if (orderReported.End is { } orderEnd)
                {
                    w.WriteString("end", orderEnd.ToString());
                }

                break;
            default:
                throw new ArgumentException($"Unknown event type {e.GetType().Name}.", nameof(e));
        }

        w.WriteEndObject();
    }

    private static SimEvent Read(JsonElement j)
    {
        if (j.GetProperty("v").GetInt32() != SchemaVersion)
        {
            throw new InvalidDataException($"Unsupported event schema version {j.GetProperty("v")}.");
        }

        var time = j.GetProperty("time").GetDouble();
        var agent = j.GetProperty("agent").GetString() ?? string.Empty;
        var type = j.GetProperty("type").GetString();
        return type switch
        {
            Tags.RunStarted => new RunStarted(time, ulong.Parse(Text(j, "seed"), NumberStyles.None, CultureInfo.InvariantCulture),
                j.GetProperty("tickRateHz").GetInt32(),
                Text(j, "terrain"), Text(j, "scenario"), Text(j, "variant"), Text(j, "engineVersion"), Text(j, "commit")),
            Tags.AgentPlaced => new AgentPlaced(time, agent, Point3(j.GetProperty("position")),
                j.TryGetProperty("side", out var side) ? Enum.Parse<Side>(side.GetString() ?? string.Empty) : null),
            Tags.WatchChanged => new WatchChanged(time, agent, Point2(j.GetProperty("direction")),
                j.GetProperty("sectors").EnumerateArray()
                    .Select(s => new ObservationSector(new Vec2(s[0].GetDouble(), s[1].GetDouble()), s[2].GetDouble())).ToList(),
                j.GetProperty("air").GetBoolean()),
            Tags.AgentMoved => new AgentMoved(time, agent, Point3(j.GetProperty("position"))),
            Tags.ActivityChanged => new ActivityChanged(time, agent, Enum.Parse<UnitActivity>(Text(j, "activity"))),
            Tags.PathPlanned => new PathPlanned(time, agent,
                j.GetProperty("waypoints").EnumerateArray().Select(Point2).ToList(), j.GetProperty("cost").GetDouble()),
            Tags.PermissionRequested => new PermissionRequested(time, agent, Text(j, "boundary"), Point2(j.GetProperty("at"))),
            Tags.PermissionAnswered => new PermissionAnswered(time, agent, Text(j, "boundary"), Enum.Parse<LeaderAnswer>(Text(j, "answer"))),
            Tags.PermissionTimedOut => new PermissionTimedOut(time, agent, Text(j, "boundary")),
            Tags.ExposedBoundRequested => new ExposedBoundRequested(time, agent),
            Tags.BoundImpossible => new BoundImpossible(time, agent, Text(j, "team")),
            Tags.SquadCannotMoveReported => new SquadCannotMoveReported(time, agent),
            Tags.ExposedBoundAnswered => new ExposedBoundAnswered(time, agent, Enum.Parse<LeaderAnswer>(Text(j, "answer"))),
            Tags.Arrived => new Arrived(time, agent, Point2(j.GetProperty("position"))),
            Tags.Blocked => new Blocked(time, agent, Text(j, "reason")),
            Tags.ShotFired => new ShotFired(time, agent, Text(j, "target"), j.GetProperty("hit").GetBoolean(),
                j.TryGetProperty("mode", out var mode) ? Enum.Parse<FireMode>(mode.GetString() ?? string.Empty) : FireMode.Aimed,
                j.TryGetProperty("rounds", out var rounds) ? rounds.GetInt32() : 1),
            Tags.DirectionFired => new DirectionFired(time, agent, Point2(j.GetProperty("aimPoint")), j.GetProperty("rounds").GetInt32()),
            Tags.OrderRejected => new OrderRejected(
                time, agent, Text(j, "order"), Enum.Parse<OrderRejectionReason>(Text(j, "reason")), Text(j, "text")),
            Tags.ShotHeard => new ShotHeard(time, agent, Text(j, "shooter"), Point2(j.GetProperty("shooterPosition")),
                j.TryGetProperty("weaponClass", out var weaponClass) ? Enum.Parse<WeaponClass>(weaponClass.GetString() ?? string.Empty) : WeaponClass.Rifle),
            Tags.EnemyEstimateChanged => new EnemyEstimateChanged(time, agent, Text(j, "squad"), j.GetProperty("fighters").GetInt32(),
                j.GetProperty("heavyMachineGun").GetBoolean()),
            Tags.HealthChanged => new HealthChanged(time, agent, Enum.Parse<Health>(Text(j, "health"))),
            Tags.CasualtyOccurred => new CasualtyOccurred(time, agent, Point2(j.GetProperty("position")), Enum.Parse<Health>(Text(j, "health"))),
            Tags.SuppressionStarted => new SuppressionStarted(time, agent, j.TryGetProperty("heavy", out var heavy) && heavy.GetBoolean()),
            Tags.SuppressionEnded => new SuppressionEnded(time, agent),
            Tags.PostureChanged => new PostureChanged(time, agent, Enum.Parse<Posture>(Text(j, "posture"))),
            Tags.SquadFormed => new SquadFormed(time, agent, Text(j, "squad"), Strings(j, "teams"), Strings(j, "teamLeaders"),
                j.TryGetProperty("formation", out var formed) ? Enum.Parse<SquadFormation>(formed.GetString() ?? string.Empty) : SquadFormation.File),
            Tags.OrderRequested => new OrderRequested(time, agent, Text(j, "squad")),
            Tags.OrderRepeated => new OrderRepeated(time, agent, Text(j, "squad")),
            Tags.EdgeDeployed => new EdgeDeployed(time, agent, Text(j, "squad")),
            Tags.FormationChanged => new FormationChanged(time, agent, Text(j, "squad"), Enum.Parse<SquadFormation>(Text(j, "formation"))),
            Tags.CommandIssued => new CommandIssued(time, agent, Text(j, "squad"), j.GetProperty("commandId").GetInt32(), Text(j, "command")),
            Tags.CommandReceived => new CommandReceived(time, agent, j.GetProperty("commandId").GetInt32()),
            Tags.LeaderChanged => new LeaderChanged(time, agent, Text(j, "squad")),
            Tags.TeamLeaderChanged => new TeamLeaderChanged(time, agent, Text(j, "squad"), Text(j, "team")),
            Tags.ContactDrillStageChanged => new ContactDrillStageChanged(time, agent, Enum.Parse<ContactDrillStage>(Text(j, "stage"))),
            Tags.ContactReported => new ContactReported(time, agent, Text(j, "attacker"), Point2(j.GetProperty("attackerPosition")))
            {
                Believed = j.TryGetProperty("believed", out var believed) ? Point2(believed) : null,
            },
            Tags.EnemySpotted => new EnemySpotted(time, agent, Text(j, "enemy"), Point2(j.GetProperty("enemyPosition"))),
            Tags.EnemyTracked => new EnemyTracked(time, agent, Text(j, "enemy"), Point2(j.GetProperty("enemyPosition"))),
            Tags.ContactLost => new ContactLost(time, agent, Text(j, "enemy")),
            Tags.FiredUpon => new FiredUpon(time, agent, Text(j, "enemy"), Point2(j.GetProperty("believed")), j.GetProperty("radius").GetDouble()),
            Tags.ContactForgotten => new ContactForgotten(time, agent, Text(j, "enemy")),
            Tags.SpotReported => new SpotReported(time, agent, Text(j, "enemy"), Point2(j.GetProperty("enemyPosition")),
                Enum.Parse<ReportMethod>(Text(j, "method"))),
            Tags.SpotReceived => new SpotReceived(time, agent, Text(j, "reporter"), Text(j, "enemy"), Point2(j.GetProperty("enemyPosition")))
            {
                Radius = j.TryGetProperty("radius", out var radius) ? radius.GetDouble() : null,
                Actual = j.TryGetProperty("actual", out var actual) ? Point2(actual) : null,
            },
            Tags.SquadHalted => new SquadHalted(time, agent, Text(j, "squad"), Text(j, "enemy")),
            Tags.SquadResumed => new SquadResumed(time, agent, Text(j, "squad")),
            Tags.CannotFireReported => new CannotFireReported(time, agent, Text(j, "leader")),
            Tags.TeamMoveRequested => new TeamMoveRequested(time, agent, Text(j, "team")),
            Tags.TeamMoveAnswered => new TeamMoveAnswered(time, agent, Text(j, "team"), j.GetProperty("granted").GetBoolean()),
            Tags.AdvanceEnded => new AdvanceEnded(time, agent, Text(j, "squad"), Enum.Parse<AdvanceEndReason>(Text(j, "reason"))),
            Tags.PositionChosen => new PositionChosen(time, agent, Point2(j.GetProperty("position")), ReadScore(j.GetProperty("score")),
                j.GetProperty("alternatives").EnumerateArray()
                    .Select(a => new ScoredPosition(Point2(a.GetProperty("position")), ReadScore(a.GetProperty("score")))).ToList(),
                j.GetProperty("noCover").GetBoolean(),
                j.TryGetProperty("spotsLooked", out var spotsLooked) ? spotsLooked.GetInt32() : null,
                j.TryGetProperty("sightLines", out var sightLines) ? sightLines.GetInt32() : null),
            Tags.PositionNotFound => new PositionNotFound(time, agent, Enum.Parse<PositionNotFoundReason>(Text(j, "reason"))),
            Tags.PositionImproved => new PositionImproved(time, agent, Point2(j.GetProperty("from")), Point2(j.GetProperty("to")),
                ReadScore(j.GetProperty("before")), ReadScore(j.GetProperty("after")), j.GetProperty("threshold").GetDouble()),
            Tags.SquadDefenceAssigned => new SquadDefenceAssigned(time, agent, Text(j, "squad"), Point2(j.GetProperty("centre")),
                Sector(j.GetProperty("threat")),
                j.GetProperty("slices").EnumerateArray()
                    .Select(s => new DefenceSlice(Text(s, "team"), s.GetProperty("from").GetDouble(), s.GetProperty("to").GetDouble(),
                        Sector(s.GetProperty("sector")))).ToList(),
                j.TryGetProperty("place", out var place) ? ReadPlace(place) : null,
                j.TryGetProperty("estimate", out var estimate) ? ReadPlaceScore(estimate) : null,
                j.TryGetProperty("alternatives", out var alternatives)
                    ? alternatives.EnumerateArray()
                        .Select(a => new ScoredPlace(ReadPlace(a.GetProperty("place")), ReadPlaceScore(a.GetProperty("score")))).ToList()
                    : null,
                ReadKind(j)),
            Tags.SquadDefenceReady => new SquadDefenceReady(time, agent, Text(j, "squad"), ReadPlace(j.GetProperty("place")),
                ReadPlaceScore(j.GetProperty("score")),
                j.GetProperty("members").EnumerateArray()
                    .Select(m => new MemberPlaceScore(Text(m, "agent"), m.GetProperty("score").GetDouble(), m.GetProperty("sight").GetDouble(),
                        m.GetProperty("weight").GetDouble())).ToList(),
                j.GetProperty("goodEnough").GetBoolean(),
                ReadKind(j)),
            Tags.SquadPositionsRemembered => new SquadPositionsRemembered(time, agent, Text(j, "squad"), Enum.Parse<PositionKind>(Text(j, "kind")),
                j.GetProperty("members").EnumerateArray()
                    .Select(m => new RememberedSpot(Text(m, "agent"), Point2(m.GetProperty("spot")), Sector(m.GetProperty("sector")))).ToList()),
            Tags.SquadExchangeSkipped => new SquadExchangeSkipped(time, agent, Text(j, "squad"), Enum.Parse<PositionKind>(Text(j, "kind")),
                Text(j, "heldBy")),
            Tags.SquadDefencePrepared => new SquadDefencePrepared(time, agent, Text(j, "squad"),
                j.GetProperty("kinds").EnumerateArray().Select(k => Enum.Parse<PositionKind>(k.GetString() ?? string.Empty)).ToList()),
            Tags.PitDug => new PitDug(time, agent, Text(j, "pit"), Point2(j.GetProperty("position"))),
            Tags.TransmissionQueued => new TransmissionQueued(time, agent, j.GetProperty("messageId").GetInt32(), Text(j, "net"),
                Enum.Parse<MessageKind>(Text(j, "kind"))),
            Tags.TransmissionStarted => new TransmissionStarted(time, agent, j.GetProperty("messageId").GetInt32(), Text(j, "net"),
                Enum.Parse<MessageKind>(Text(j, "kind"))),
            Tags.TransmissionEnded => new TransmissionEnded(time, agent, j.GetProperty("messageId").GetInt32()),
            Tags.TransmissionReceived => new TransmissionReceived(time, agent, j.GetProperty("messageId").GetInt32(), Text(j, "sender")),
            Tags.TransmissionCut => new TransmissionCut(time, agent, j.GetProperty("messageId").GetInt32()),
            Tags.TransmissionMissed => new TransmissionMissed(time, agent, j.GetProperty("messageId").GetInt32(), Text(j, "sender"),
                Enum.Parse<MissReason>(Text(j, "reason"))),
            Tags.TransmissionRelayed => new TransmissionRelayed(time, agent, j.GetProperty("messageId").GetInt32(),
                j.GetProperty("relayOf").GetInt32()),
            Tags.TransmissionRefused => new TransmissionRefused(time, agent, Enum.Parse<MessageKind>(Text(j, "kind")),
                Enum.Parse<TransmitRefusalReason>(Text(j, "reason")), Text(j, "text")),
            Tags.PlatoonOrderSent => new PlatoonOrderSent(time, agent, j.GetProperty("orderId").GetInt32(), Text(j, "squad"), Text(j, "order")),
            Tags.PlatoonOrderArrived => new PlatoonOrderArrived(time, agent, j.GetProperty("orderId").GetInt32(), Text(j, "squad"),
                Text(j, "sender"), Text(j, "order")),
            Tags.PlatoonOrderRefused => new PlatoonOrderRefused(time, agent, j.GetProperty("orderId").GetInt32(), Text(j, "squad"),
                Enum.Parse<OrderRejectionReason>(Text(j, "reason")), Text(j, "text")),
            Tags.PlatoonOrderLapsed => new PlatoonOrderLapsed(time, agent, j.GetProperty("orderId").GetInt32(), Text(j, "squad"),
                Enum.Parse<OrderLapseReason>(Text(j, "reason"))),
            Tags.OrderReported => new OrderReported(time, agent, j.GetProperty("orderId").GetInt32(), Text(j, "squad"),
                Enum.Parse<SquadStage>(Text(j, "stage")),
                j.TryGetProperty("end", out var orderEnd) ? Enum.Parse<OrderEnd>(orderEnd.GetString() ?? string.Empty) : null),
            _ => throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Unknown event type '{type}'.")),
        };
    }

    private static string TagOf(SimEvent e) => e switch
    {
        RunStarted => Tags.RunStarted,
        AgentPlaced => Tags.AgentPlaced,
        WatchChanged => Tags.WatchChanged,
        AgentMoved => Tags.AgentMoved,
        ActivityChanged => Tags.ActivityChanged,
        PathPlanned => Tags.PathPlanned,
        PermissionRequested => Tags.PermissionRequested,
        PermissionAnswered => Tags.PermissionAnswered,
        PermissionTimedOut => Tags.PermissionTimedOut,
        ExposedBoundRequested => Tags.ExposedBoundRequested,
        BoundImpossible => Tags.BoundImpossible,
        SquadCannotMoveReported => Tags.SquadCannotMoveReported,
        ExposedBoundAnswered => Tags.ExposedBoundAnswered,
        Arrived => Tags.Arrived,
        Blocked => Tags.Blocked,
        ShotFired => Tags.ShotFired,
        DirectionFired => Tags.DirectionFired,
        OrderRejected => Tags.OrderRejected,
        ShotHeard => Tags.ShotHeard,
        EnemyEstimateChanged => Tags.EnemyEstimateChanged,
        HealthChanged => Tags.HealthChanged,
        CasualtyOccurred => Tags.CasualtyOccurred,
        SuppressionStarted => Tags.SuppressionStarted,
        SuppressionEnded => Tags.SuppressionEnded,
        PostureChanged => Tags.PostureChanged,
        SquadFormed => Tags.SquadFormed,
        OrderRequested => Tags.OrderRequested,
        OrderRepeated => Tags.OrderRepeated,
        EdgeDeployed => Tags.EdgeDeployed,
        FormationChanged => Tags.FormationChanged,
        CommandIssued => Tags.CommandIssued,
        CommandReceived => Tags.CommandReceived,
        LeaderChanged => Tags.LeaderChanged,
        TeamLeaderChanged => Tags.TeamLeaderChanged,
        ContactDrillStageChanged => Tags.ContactDrillStageChanged,
        ContactReported => Tags.ContactReported,
        EnemySpotted => Tags.EnemySpotted,
        EnemyTracked => Tags.EnemyTracked,
        ContactLost => Tags.ContactLost,
        FiredUpon => Tags.FiredUpon,
        ContactForgotten => Tags.ContactForgotten,
        SpotReported => Tags.SpotReported,
        SpotReceived => Tags.SpotReceived,
        SquadHalted => Tags.SquadHalted,
        SquadResumed => Tags.SquadResumed,
        CannotFireReported => Tags.CannotFireReported,
        TeamMoveRequested => Tags.TeamMoveRequested,
        TeamMoveAnswered => Tags.TeamMoveAnswered,
        AdvanceEnded => Tags.AdvanceEnded,
        PositionChosen => Tags.PositionChosen,
        PositionNotFound => Tags.PositionNotFound,
        PositionImproved => Tags.PositionImproved,
        SquadDefenceAssigned => Tags.SquadDefenceAssigned,
        SquadDefenceReady => Tags.SquadDefenceReady,
        SquadPositionsRemembered => Tags.SquadPositionsRemembered,
        SquadExchangeSkipped => Tags.SquadExchangeSkipped,
        SquadDefencePrepared => Tags.SquadDefencePrepared,
        PitDug => Tags.PitDug,
        TransmissionQueued => Tags.TransmissionQueued,
        TransmissionStarted => Tags.TransmissionStarted,
        TransmissionEnded => Tags.TransmissionEnded,
        TransmissionReceived => Tags.TransmissionReceived,
        TransmissionCut => Tags.TransmissionCut,
        TransmissionRefused => Tags.TransmissionRefused,
        PlatoonOrderSent => Tags.PlatoonOrderSent,
        PlatoonOrderArrived => Tags.PlatoonOrderArrived,
        PlatoonOrderRefused => Tags.PlatoonOrderRefused,
        TransmissionMissed => Tags.TransmissionMissed,
        TransmissionRelayed => Tags.TransmissionRelayed,
        PlatoonOrderLapsed => Tags.PlatoonOrderLapsed,
        OrderReported => Tags.OrderReported,
        _ => throw new ArgumentException($"Unknown event type {e.GetType().Name}.", nameof(e)),
    };

    private static string Text(JsonElement j, string name) => j.GetProperty(name).GetString() ?? string.Empty;

    private static List<string> Strings(JsonElement j, string name) =>
        j.GetProperty(name).EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();

    private static void WriteScore(Utf8JsonWriter w, string name, PositionScore score)
    {
        w.WriteStartObject(name);
        w.WriteNumber("cover", Finite(score.Cover, name));
        w.WriteNumber("fieldOfFire", Finite(score.FieldOfFire, name));
        w.WriteNumber("elevation", Finite(score.Elevation, name));
        w.WriteNumber("cost", Finite(score.Cost, name));
        w.WriteNumber("total", Finite(score.Total, name));
        WriteIfNotZero(w, "concealment", score.Concealment, name);
        WriteIfNotZero(w, "forestEdge", score.ForestEdge, name);
        WriteIfNotZero(w, "outsideArea", score.OutsideArea, name);
        WriteIfNotZero(w, "spacing", score.Spacing, name);
        WriteIfNotZero(w, "fireLane", score.FireLane, name);
        WriteIfNotZero(w, "pit", score.Pit, name);
        w.WriteEndObject();
    }

    /// <summary>
    /// Score terms added in backlogs 0008 and 0014 are written only when not 0, so older scores round-trip unchanged.
    /// </summary>
    private static void WriteIfNotZero(Utf8JsonWriter w, string field, double value, string name)
    {
        if (value != 0)
        {
            w.WriteNumber(field, Finite(value, name));
        }
    }

    private static PositionScore ReadScore(JsonElement j) => new(
        j.GetProperty("cover").GetDouble(), j.GetProperty("fieldOfFire").GetDouble(), j.GetProperty("elevation").GetDouble(),
        j.GetProperty("cost").GetDouble(), j.GetProperty("total").GetDouble(),
        Optional(j, "concealment"), Optional(j, "forestEdge"), Optional(j, "outsideArea"), Optional(j, "spacing"), Optional(j, "fireLane"),
        Optional(j, "pit"));

    private static double Optional(JsonElement j, string name) => j.TryGetProperty(name, out var value) ? value.GetDouble() : 0;

    private static void WriteStrings(Utf8JsonWriter w, string name, IReadOnlyList<string> values)
    {
        w.WriteStartArray(name);
        foreach (var value in values)
        {
            w.WriteStringValue(value);
        }

        w.WriteEndArray();
    }

    private static void WritePoint(Utf8JsonWriter w, string name, Vec2 p)
    {
        w.WritePropertyName(name);
        WritePointValue(w, name, p);
    }

    private static void WritePointValue(Utf8JsonWriter w, string field, Vec2 p)
    {
        w.WriteStartArray();
        w.WriteNumberValue(Finite(p.X, field));
        w.WriteNumberValue(Finite(p.Y, field));
        w.WriteEndArray();
    }

    private static void WritePoint(Utf8JsonWriter w, string name, Vec3 p)
    {
        w.WriteStartArray(name);
        w.WriteNumberValue(Finite(p.X, name));
        w.WriteNumberValue(Finite(p.Y, name));
        w.WriteNumberValue(Finite(p.Z, name));
        w.WriteEndArray();
    }

    /// <summary>Returns <paramref name="value"/>, or throws if it is NaN or infinite: the log holds only finite numbers (ADR 0014).</summary>
    private static double Finite(double value, string field) => double.IsFinite(value)
        ? value
        : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
            $"Field '{field}' is {value}, not finite; the event log holds only finite numbers."));

    private static Vec2 Point2(JsonElement a) => new(a[0].GetDouble(), a[1].GetDouble());

    /// <summary>A sector as written by <see cref="WriteSector"/>: its centre's x and y, then its width in degrees.</summary>
    private static ObservationSector Sector(JsonElement a) => new(new Vec2(a[0].GetDouble(), a[1].GetDouble()), a[2].GetDouble());

    private static void WriteSector(Utf8JsonWriter w, string name, ObservationSector sector)
    {
        w.WriteStartArray(name);
        w.WriteNumberValue(Finite(sector.Centre.X, name));
        w.WriteNumberValue(Finite(sector.Centre.Y, name));
        w.WriteNumberValue(Finite(sector.WidthDegrees, name));
        w.WriteEndArray();
    }

    /// <summary>A place (backlog 0009): its right, left, rear and front edge in metres from the area's centre.</summary>
    private static void WritePlace(Utf8JsonWriter w, DefencePlace place)
    {
        w.WriteStartArray("place");
        w.WriteNumberValue(Finite(place.FromMeters, "place"));
        w.WriteNumberValue(Finite(place.ToMeters, "place"));
        w.WriteNumberValue(Finite(place.BackMeters, "place"));
        w.WriteNumberValue(Finite(place.FrontMeters, "place"));
        w.WriteEndArray();
    }

    /// <summary>
    /// The kind of positions a placement is for (backlog 0013), written last and only when it is not the primary positions,
    /// so older lines write back unchanged (ADR 0014).
    /// </summary>
    private static void WriteKindIfNotPrimary(Utf8JsonWriter w, PositionKind kind)
    {
        if (kind != PositionKind.Primary)
        {
            w.WriteString("kind", kind.ToString());
        }
    }

    private static PositionKind ReadKind(JsonElement j) =>
        j.TryGetProperty("kind", out var kind) ? Enum.Parse<PositionKind>(kind.GetString() ?? string.Empty) : PositionKind.Primary;

    private static DefencePlace ReadPlace(JsonElement a) => new(a[0].GetDouble(), a[1].GetDouble(), a[2].GetDouble(), a[3].GetDouble());

    private static void WritePlaceScore(Utf8JsonWriter w, string name, SquadPlaceScore score)
    {
        w.WriteStartObject(name);
        w.WriteNumber("combined", Finite(score.Combined, name));
        w.WriteNumber("sight", Finite(score.Sight, name));
        w.WriteNumber("total", Finite(score.Total, name));
        w.WriteEndObject();
    }

    private static SquadPlaceScore ReadPlaceScore(JsonElement j) =>
        new(j.GetProperty("combined").GetDouble(), j.GetProperty("sight").GetDouble(), j.GetProperty("total").GetDouble());

    private static Vec3 Point3(JsonElement a) => new(a[0].GetDouble(), a[1].GetDouble(), a[2].GetDouble());

    /// <summary>
    /// The type tags written in the <c>type</c> field: on-disk names; never change a value (ADR 0014). A renamed record
    /// keeps its old tag.
    /// </summary>
    private static class Tags
    {
        public const string RunStarted = "RunStarted";

        public const string AgentPlaced = "AgentPlaced";

        public const string WatchChanged = "WatchChanged";

        public const string AgentMoved = "AgentMoved";

        public const string ActivityChanged = "ActivityChanged";

        public const string PathPlanned = "PathPlanned";

        public const string PermissionRequested = "PermissionRequested";

        public const string PermissionAnswered = "PermissionAnswered";

        public const string PermissionTimedOut = "PermissionTimedOut";

        public const string ExposedBoundRequested = "ExposedBoundRequested";

        public const string ExposedBoundAnswered = "ExposedBoundAnswered";

        public const string BoundImpossible = "BoundImpossible";

        public const string SquadCannotMoveReported = "SquadCannotMoveReported";

        public const string Arrived = "Arrived";

        public const string Blocked = "Blocked";

        public const string ShotFired = "ShotFired";

        public const string DirectionFired = "DirectionFired";

        public const string OrderRejected = "OrderRejected";

        public const string ShotHeard = "ShotHeard";

        public const string EnemyEstimateChanged = "EnemyEstimateChanged";

        public const string HealthChanged = "HealthChanged";

        public const string CasualtyOccurred = "CasualtyOccurred";

        public const string SuppressionStarted = "SuppressionStarted";

        public const string SuppressionEnded = "SuppressionEnded";

        public const string PostureChanged = "PostureChanged";

        public const string SquadFormed = "SquadFormed";

        public const string OrderRequested = "OrderRequested";

        public const string OrderRepeated = "OrderRepeated";

        public const string EdgeDeployed = "EdgeDeployed";

        public const string FormationChanged = "FormationChanged";

        public const string CommandIssued = "CommandIssued";

        public const string CommandReceived = "CommandReceived";

        public const string LeaderChanged = "LeaderChanged";

        public const string TeamLeaderChanged = "TeamLeaderChanged";

        public const string ContactDrillStageChanged = "ContactDrillStageChanged";

        public const string ContactReported = "ContactReported";

        public const string EnemySpotted = "EnemySpotted";

        public const string EnemyTracked = "EnemyTracked";

        public const string ContactLost = "ContactLost";
        public const string FiredUpon = "FiredUpon";
        public const string ContactForgotten = "ContactForgotten";

        public const string SpotReported = "SpotReported";

        public const string SpotReceived = "SpotReceived";

        public const string SquadHalted = "SquadHalted";

        public const string SquadResumed = "SquadResumed";

        public const string CannotFireReported = "CannotFireReported";

        public const string TeamMoveRequested = "TeamMoveRequested";

        public const string TeamMoveAnswered = "TeamMoveAnswered";

        public const string AdvanceEnded = "AdvanceEnded";
        public const string PositionChosen = "PositionChosen";
        public const string PositionNotFound = "PositionNotFound";
        public const string PositionImproved = "PositionImproved";
        public const string SquadDefenceAssigned = "SquadDefenceAssigned";
        public const string SquadDefenceReady = "SquadDefenceReady";
        public const string SquadPositionsRemembered = "SquadPositionsRemembered";
        public const string SquadExchangeSkipped = "SquadExchangeSkipped";
        public const string SquadDefencePrepared = "SquadDefencePrepared";
        public const string PitDug = "PitDug";
        public const string TransmissionQueued = "TransmissionQueued";
        public const string TransmissionStarted = "TransmissionStarted";
        public const string TransmissionEnded = "TransmissionEnded";
        public const string TransmissionReceived = "TransmissionReceived";
        public const string TransmissionCut = "TransmissionCut";
        public const string TransmissionRefused = "TransmissionRefused";
        public const string PlatoonOrderSent = "PlatoonOrderSent";
        public const string PlatoonOrderArrived = "PlatoonOrderArrived";
        public const string PlatoonOrderRefused = "PlatoonOrderRefused";
        public const string TransmissionMissed = "TransmissionMissed";
        public const string TransmissionRelayed = "TransmissionRelayed";
        public const string PlatoonOrderLapsed = "PlatoonOrderLapsed";
        public const string OrderReported = "OrderReported";
    }
}

/// <summary>Rebuilds the simulation state from an event log, as the viewer's replay does.</summary>
public static class EventReplay
{
    /// <summary>Events this close after the requested time still count, so 0.15 s at 20 Hz includes tick 3 (0.15000000000000002 s).</summary>
    public const double TimeTolerance = Tolerance.Epsilon;

    /// <summary>
    /// Every agent's position, activity, health, posture, suppression and drill stage, and every squad's leaders,
    /// after all events up to <paramref name="timeSeconds"/>. A leader out of action leaves its place empty until a
    /// successor takes over.
    /// </summary>
    public static WorldSnapshot SnapshotAt(IReadOnlyList<SimEvent> events, double timeSeconds)
    {
        ArgumentNullException.ThrowIfNull(events);
        var agents = new SortedDictionary<string, AgentSnapshot>(StringComparer.Ordinal);
        var squads = new SortedDictionary<string, SquadSnapshot>(StringComparer.Ordinal);
        var teams = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var known = new SortedDictionary<string, SortedDictionary<string, KnownEnemySnapshot>>(StringComparer.Ordinal);
        var watches = new SortedDictionary<string, WatchSnapshot>(StringComparer.Ordinal);
        foreach (var e in events)
        {
            if (e.Time > timeSeconds + TimeTolerance)
            {
                break;
            }

            ApplySquadEvent(squads, teams, e);
            switch (e)
            {
                case EnemySpotted spotted:
                    Know(known, e, spotted.EnemyId, spotted.EnemyPosition, ContactSource.Observed);
                    break;
                case EnemyTracked tracked:
                    Know(known, e, tracked.EnemyId, tracked.EnemyPosition, ContactSource.Observed);
                    break;
                case SpotReceived received:
                    // Since backlog 0015 B4 an agent that observes the enemy hears no report of it; a log written before B4
                    // may still have one, which moved the contact and left it observed.
                    var observed = known.TryGetValue(e.AgentId, out var told) && told.TryGetValue(received.EnemyId, out var was) &&
                        was.Source == ContactSource.Observed;
                    Know(known, e, received.EnemyId, received.EnemyPosition, observed ? ContactSource.Observed : ContactSource.Reported,
                        received.Radius ?? 0);
                    break;
                case ContactLost lost when known.TryGetValue(e.AgentId, out var enemies) && enemies.TryGetValue(lost.EnemyId, out var contact):
                    enemies[lost.EnemyId] = contact with { Source = ContactSource.LastSeen, TimeSeconds = e.Time };
                    break;
                case FiredUpon fired:
                    // Not logged for fire from an enemy the agent observes: that sets no contact (Perceive).
                    Know(known, e, fired.EnemyId, fired.Believed, ContactSource.FiredUpon, fired.Radius);
                    break;
                case ContactForgotten forgotten when known.TryGetValue(e.AgentId, out var forgetting):
                    forgetting.Remove(forgotten.EnemyId);
                    break;
                case AgentPlaced placed:
                    agents[e.AgentId] = new AgentSnapshot(e.AgentId, placed.Position, UnitActivity.Idle, Side: placed.Side);
                    watches[e.AgentId] = new WatchSnapshot(e.AgentId, Units.Unit.InitialWatchDirection, [], false);
                    break;
                case WatchChanged watch:
                    watches[e.AgentId] = new WatchSnapshot(e.AgentId, watch.Direction, watch.Sectors, watch.WatchesAir);
                    break;
                case AgentMoved moved when agents.TryGetValue(e.AgentId, out var agent):
                    agents[e.AgentId] = agent with { Position = moved.Position };
                    break;
                case ActivityChanged changed when agents.TryGetValue(e.AgentId, out var agent):
                    agents[e.AgentId] = agent with { Activity = changed.Activity };
                    break;
                case HealthChanged health when agents.TryGetValue(e.AgentId, out var agent):
                    agents[e.AgentId] = agent with { Health = health.Health };
                    break;
                case PostureChanged posture when agents.TryGetValue(e.AgentId, out var agent):
                    agents[e.AgentId] = agent with { Posture = posture.Posture };
                    break;
                case SuppressionStarted started when agents.TryGetValue(e.AgentId, out var agent):
                    agents[e.AgentId] = agent with { Suppressed = true, HeavilySuppressed = started.Heavy };
                    break;
                case SuppressionEnded when agents.TryGetValue(e.AgentId, out var agent):
                    agents[e.AgentId] = agent with { Suppressed = false, HeavilySuppressed = false };
                    break;
                case ContactDrillStageChanged stage when agents.TryGetValue(e.AgentId, out var agent):
                    agents[e.AgentId] = agent with
                    {
                        DrillStage = stage.Stage,
                        AwaitingOrders = stage.Stage != ContactDrillStage.None && agent.AwaitingOrders,
                    };
                    break;
                case ContactReported when agents.TryGetValue(e.AgentId, out var agent):
                    agents[e.AgentId] = agent with { AwaitingOrders = true };
                    break;
                default:
                    break;
            }
        }

        return new WorldSnapshot(timeSeconds, agents.Values.ToList())
        {
            Squads = squads.Values.ToList(),
            // An observed contact is refreshed every tick (ADR 0019): its time is the snapshot's, as in the live state, and its
            // posture the enemy's, from PostureChanged. Any other contact has no posture (backlog 0015 B3).
            KnownEnemies = known.SelectMany(a => a.Value.Values.Select(k => k.Source == ContactSource.Observed
                ? k with { TimeSeconds = timeSeconds, Posture = agents.TryGetValue(k.EnemyId, out var enemy) ? enemy.Posture : null }
                : k)).ToList(),
            Watches = watches.Values.ToList(),
        };
    }

    /// <summary>The agent of <paramref name="e"/> knows <paramref name="enemyId"/> at a position from a source, from the event's time.</summary>
    private static void Know(
        SortedDictionary<string, SortedDictionary<string, KnownEnemySnapshot>> known, SimEvent e, string enemyId, Vec2 position, ContactSource source,
        double radius = 0)
    {
        if (!known.TryGetValue(e.AgentId, out var enemies))
        {
            enemies = new SortedDictionary<string, KnownEnemySnapshot>(StringComparer.Ordinal);
            known.Add(e.AgentId, enemies);
        }

        enemies[enemyId] = new KnownEnemySnapshot(e.AgentId, enemyId, position) { Source = source, TimeSeconds = e.Time, Radius = radius };
    }

    private static void ApplySquadEvent(
        SortedDictionary<string, SquadSnapshot> squads, SortedDictionary<string, List<string>> teams, SimEvent e)
    {
        switch (e)
        {
            case SquadFormed formed:
                squads[formed.SquadId] = new SquadSnapshot(formed.SquadId, formed.AgentId, [.. formed.TeamLeaderIds], formed.Formation);
                teams[formed.SquadId] = [.. formed.Teams];
                break;
            case FormationChanged formation when squads.TryGetValue(formation.SquadId, out var squad):
                squads[squad.Id] = squad with { Formation = formation.Formation };
                break;
            case SquadHalted halted when squads.TryGetValue(halted.SquadId, out var squad):
                squads[squad.Id] = squad with { Halted = true };
                break;
            case SquadResumed resumed when squads.TryGetValue(resumed.SquadId, out var squad):
                squads[squad.Id] = squad with { Halted = false };
                break;
            case LeaderChanged leader when squads.TryGetValue(leader.SquadId, out var squad):
                squads[squad.Id] = squad with { LeaderId = leader.AgentId };
                break;
            case TeamLeaderChanged teamLeader when squads.TryGetValue(teamLeader.SquadId, out var squad):
                var team = teams[squad.Id].IndexOf(teamLeader.Team);
                if (team >= 0)
                {
                    var leaders = squad.TeamLeaderIds.ToArray();
                    leaders[team] = teamLeader.AgentId;
                    squads[squad.Id] = squad with { TeamLeaderIds = leaders };
                }

                break;
            case HealthChanged { Health: Health.OutOfAction } casualty:
                foreach (var id in squads.Keys.ToList())
                {
                    var s = squads[id];
                    squads[id] = s with
                    {
                        LeaderId = s.LeaderId == casualty.AgentId ? null : s.LeaderId,
                        TeamLeaderIds = s.TeamLeaderIds.Select(t => t == casualty.AgentId ? null : t).ToArray(),
                    };
                }

                break;
            default:
                break;
        }
    }
}
