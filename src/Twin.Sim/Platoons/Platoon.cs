using Twin.Sim.Geometry;
using Twin.Sim.Orders;

namespace Twin.Sim.Platoons;

/// <summary>A platoon: a leader group and squads that move together on the platoon leader's orders (backlog 0025).</summary>
public sealed class Platoon
{
    internal Platoon(PlatoonDefinition definition)
    {
        Id = definition.Id;
        LeaderGroup = [.. definition.LeaderGroup];
        Squads = [.. definition.Squads];
        Formation = definition.Formation;
        LeaderId = LeaderGroup.Single(m => m.Role == PlatoonRole.PlatoonLeader).UnitId;
    }

    /// <summary>The platoon's id.</summary>
    public string Id { get; }

    /// <summary>The platoon leader.</summary>
    public string LeaderId { get; }

    /// <summary>The leader group, as defined.</summary>
    public IReadOnlyList<PlatoonMember> LeaderGroup { get; }

    /// <summary>The squads by id, the 1st squad first.</summary>
    public IReadOnlyList<string> Squads { get; }

    /// <summary>The formation the platoon moves in.</summary>
    public PlatoonFormation Formation { get; internal set; }

    /// <summary>The platoon leader's own shortened move while the platoon moves, or null.</summary>
    internal MoveTo? LeaderOrder { get; set; }

    /// <summary>The direction of the platoon's move.</summary>
    internal Vec2 Direction { get; set; } = new(1, 0);

    /// <summary>Moves given to followers that the move ended before they took effect: the order queue drops them.</summary>
    internal List<MoveTo> Withdrawn { get; } = [];

    /// <summary>The followers of the current move: squad leaders and leader-group members, by unit id.</summary>
    internal SortedDictionary<string, Follower> Followers { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// A squad leader (by its squad) or a leader-group member taking its place in the platoon's move.
    /// </summary>
    internal sealed class Follower(string? squadId, string? unitId, Vec2 offset, Squads.SquadFormation formation, int commandId, double due)
    {
        /// <summary>The squad it leads, or null for a leader-group member.</summary>
        public string? SquadId { get; } = squadId;

        /// <summary>The unit following: the leader-group member, or the squad leader the command reached.</summary>
        public string? UnitId { get; set; } = unitId;

        /// <summary>Its place (along, across) relative to the platoon leader, across positive to the left.</summary>
        public Vec2 Offset { get; } = offset;

        /// <summary>The formation its squad moves in.</summary>
        public Squads.SquadFormation Formation { get; } = formation;

        /// <summary>The platoon command it acts on.</summary>
        public int CommandId { get; } = commandId;

        /// <summary>When the command reaches it.</summary>
        public double Due { get; } = due;

        /// <summary>True once it has acted on the command.</summary>
        public bool Received { get; set; }

        /// <summary>The move it was given; null once it is done or has another order.</summary>
        public MoveTo? Order { get; set; }

        /// <summary>True once its move has taken effect (a squad leader's goes through the order queue).</summary>
        public bool Started { get; set; }

        /// <summary>True once it is done with this move.</summary>
        public bool Done { get; set; }
    }

    internal void AddTo(StateHasher hash)
    {
        hash.Add(Id);
        hash.Add((long)Formation);
        hash.Add(LeaderOrder);
        hash.Add(Direction);
        hash.Add(Withdrawn.Count);
        hash.AddAll(Followers, f =>
        {
            hash.Add(f.Key);
            hash.Add(f.Value.UnitId);
            hash.Add(f.Value.Due);
            hash.Add(f.Value.Order);
            hash.Add(f.Value.Received);
            hash.Add(f.Value.Started);
            hash.Add(f.Value.Done);
        });
    }
}
