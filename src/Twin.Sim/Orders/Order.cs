using System.Diagnostics.CodeAnalysis;
using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;

namespace Twin.Sim.Orders;

/// <summary>
/// Base type for everything a unit can be told to do. Orders are immutable data.
/// They are validated when issued and take effect at the start of the next tick.
/// </summary>
public abstract record Order
{
    /// <summary>Adds the order's type and every field to the state hash.</summary>
    internal abstract void AddTo(StateHasher hash);
}

/// <summary>Move along the ground to a map position. Height follows the terrain.</summary>
/// <param name="Destination">Target map position in meters.</param>
public sealed record MoveTo(Vec2 Destination) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(MoveTo));
        hash.Add(Destination);
    }
}

/// <summary>
/// A squad order (backlog 0006): take <paramref name="Objective"/>, advancing by bounds, caterpillar style. While the
/// squad leader knows of no enemy the squad moves there in formation, as on <see cref="MoveTo"/>; once it knows of one, the
/// teams bound past each other, one at a time, each to the best terrain from which it can fire, until the whole squad
/// holds the objective or the front team is at assault distance. Accepted only by the leader of a squad, for a point on
/// the map. Another movement order or <see cref="Stop"/> to the leader ends the advance.
/// </summary>
/// <param name="Objective">The point to take, in map coordinates.</param>
public sealed record TakeObjective(Vec2 Objective) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(TakeObjective));
        hash.Add(Objective);
    }
}

/// <summary>
/// A squad order (backlog 0006 A2, AW10): hold or defend <paramref name="Position"/> (pidä / puolusta). The squad goes there
/// if it is not there (as on <see cref="TakeObjective"/>, by bounds in contact), then holds and fires; while the order
/// stands the leader neither strikes on its own nor chases an enemy. Accepted only by the leader of a squad, for a point on
/// the map.
/// </summary>
/// <param name="Position">The point to defend, in map coordinates.</param>
public sealed record Defend(Vec2 Position) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(Defend));
        hash.Add(Position);
    }
}

/// <summary>
/// A squad order (backlog 0006 A2, AW11): attack toward <paramref name="Objective"/> and strike any enemy met (hyökkää ja
/// lyö). The squad takes the objective as on <see cref="TakeObjective"/>, but every enemy the leader knows of on the way is
/// struck to the end, weak or strong, with no breaking off; then the squad goes on to the objective. Accepted only by the
/// leader of a squad, for a point on the map.
/// </summary>
/// <param name="Objective">The point to attack toward, in map coordinates.</param>
public sealed record Attack(Vec2 Objective) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(Attack));
        hash.Add(Objective);
    }
}

/// <summary>
/// A squad order (backlog 0006 A2d, RC1): reconnoitre <paramref name="Point"/>, staying quiet (tiedustele). The squad moves
/// there as on <see cref="MoveTo"/>, but an enemy it meets starts a reconnaissance contact, not a contact (RC2): the squad
/// halts and gives itself away to nobody: its leader neither strikes nor distributes fire, and its members fire only back
/// at whoever fires at them, whatever their rules of engagement. The leader gives each team a watch by direction (RC3).
/// It stands until the platoon leader's next order. Accepted only by the leader of a squad, for a point on the map.
/// </summary>
/// <param name="Point">The point to reconnoitre, in map coordinates.</param>
public sealed record Reconnoitre(Vec2 Point) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(Reconnoitre));
        hash.Add(Point);
    }
}

/// <summary>
/// A squad order (backlog 0006 A2e, BC1–BC4; A2e2): break contact (irtaudu) and go to <paramref name="RallyPoint"/>. In
/// contact the teams bound back toward the rally point, one at a time, each behind the rearmost team, while the others fire;
/// once no member following the squad has been in sight of an enemy or under fire for
/// <see cref="Squads.AdvanceRules.OutOfContactSeconds"/>, the squad has broken contact: it moves to the rally point in
/// formation and holds there, and the enemies of that contact are dropped (seeing one again is a new contact). With no
/// enemy known it is a move to the rally point in formation. Until the squad decides otherwise it stands as a hold: the
/// leader does not strike on its own. What happens at a rally point still in contact, and on a new contact after the
/// contact was broken, follows <paramref name="Intent"/> (BC3b, BC4b). Accepted only by the leader of a squad, for a point
/// on the map.
/// </summary>
/// <param name="RallyPoint">Where the squad withdraws to, in map coordinates.</param>
/// <param name="Intent">The platoon leader's intent (BC8): to the point (the default), or entirely away from the enemy.</param>
public sealed record BreakContact(Vec2 RallyPoint, BreakContactIntent Intent = BreakContactIntent.ToPoint) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(BreakContact));
        hash.Add(RallyPoint);
        hash.Add((long)Intent);
    }
}

/// <summary>The platoon leader's intent when it orders a squad to break contact (backlog 0006 A2e2, BC8).</summary>
public enum BreakContactIntent
{
    /// <summary>
    /// Break contact to the rally point, for example to counterattack or take up a position from there. At the rally point
    /// still in contact, and on a new contact after the contact was broken, the squad leader decides as in any contact: it
    /// strikes a weak enemy and holds and fires against a strong one (BC3b, BC4b).
    /// </summary>
    ToPoint,

    /// <summary>
    /// Get away from the enemy. At the rally point still in contact the squad leader picks the next good point behind it and
    /// bounds on to it, which is the squad's rally point from then on (BC3b); a new contact after the contact was broken
    /// breaks contact again, with no strike (BC4b).
    /// </summary>
    Entirely,
}

/// <summary>
/// Halt where the unit is (backlog 0001). On the next tick the current order ends, including a
/// <see cref="FireAt"/>, so the unit stops shooting too. The unit keeps no current order and has zero velocity.
/// It becomes idle on that tick, or, if it is in a combat state (suppressed, pinned, changing posture), once that
/// state ends. Accepted for an idle unit, where it has no effect.
/// </summary>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
    Justification = "C#-only codebase; Stop is the order's domain name used in tests, the state hash and docs")]
public sealed record Stop : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(Stop));
    }
}

/// <summary>
/// Move through a corridor to its last centerline point (spec v0.1): plan a route that respects the corridor and its
/// hard boundaries, ask the leader for permission when the boundaries make the route too long, then follow it.
/// </summary>
/// <param name="Corridor">The corridor; the destination is its last centerline point.</param>
public sealed record MoveThroughCorridor(Corridor Corridor) : Order
{
    /// <summary>The agent's destination B.</summary>
    public Vec2 Destination => Corridor.Centerline[^1];

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(MoveThroughCorridor));
        Corridor?.AddTo(hash); // hashed before it is validated: a platoon order on its way (backlog 0025) can lack parts
    }
}

/// <summary>
/// Shoot at an enemy while it is visible and in range, until it is out of action or the order is replaced
/// (backlog 0002). Rejected for no target, an unknown target, oneself or an agent on one's own side.
/// </summary>
/// <param name="TargetId">The enemy.</param>
public sealed record FireAt(string TargetId) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(FireAt));
        hash.Add(TargetId);
    }
}

/// <summary>Ends a <see cref="FireAt"/> order. Any other current order is kept.</summary>
public sealed record CeaseFire : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(CeaseFire));
    }
}

/// <summary>
/// Take a posture. Takes the rules' posture-change time, during which the agent neither moves nor shoots.
/// The agent keeps its current order.
/// </summary>
/// <param name="Posture">The posture.</param>
public sealed record SetPosture(Posture Posture) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SetPosture));
        hash.Add((long)Posture);
    }
}

/// <summary>
/// A squad order (backlog 0004): the squad leader commands its squad to take a posture ("Maahan!"). Accepted only by the
/// leader of a squad. The leader takes the posture at once; every other member takes it when the command reaches it
/// (<see cref="Squads.SquadDoctrine"/>). Everyone keeps its current order.
/// </summary>
/// <param name="Posture">The posture.</param>
public sealed record SetSquadPosture(Posture Posture) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SetSquadPosture));
        hash.Add((long)Posture);
    }
}

/// <summary>
/// A squad order (backlog 0004, S2a): the squad leader commands a formation. Accepted only by the leader of a squad. The
/// squad's formation changes at once; each member takes its new slot when the command reaches it. The leader keeps its
/// current order.
/// </summary>
/// <param name="Formation">The formation.</param>
public sealed record SetSquadFormation(Squads.SquadFormation Formation) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SetSquadFormation));
        hash.Add((long)Formation);
    }
}

/// <summary>
/// Back to the squad (backlog 0004, S2a): a member detached from its squad's movement by an order given straight to it
/// (any order but this one) ends that order and follows the squad again. Rejected for a squad leader and for an agent
/// outside a squad; accepted for a member already following, where it changes nothing.
/// </summary>
public sealed record Rejoin : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(Rejoin));
    }
}

/// <summary>
/// Watch toward a direction (tähystä suuntaan; backlog 0004 S5a1): the agent stops, as with <see cref="Stop"/>, and
/// watches <paramref name="Direction"/> (any length) until something else turns it. Rejected for a zero direction.
/// </summary>
/// <param name="Direction">Where to watch, in map coordinates.</param>
public sealed record Watch(Vec2 Direction) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(Watch));
        hash.Add(Direction);
    }
}

/// <summary>
/// A squad order (backlog 0004 S5a1): a squad halted on a spotted enemy moves on. The leader takes up its suspended
/// movement order; every member learns of the enemies the leader knows and takes back the posture it had before the
/// halt. Accepted only by the leader of a squad; changes nothing for a squad that is not halted.
/// </summary>
public sealed record ResumeMovement : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(ResumeMovement));
    }
}

/// <summary>
/// A squad order (backlog 0004 S5b): the squad leader distributes the squad's fire over the enemies it knows of. Its front
/// spans the bearings to them, widened on each side (<see cref="Squads.SquadDoctrine.FrontMarginDegrees"/>); each team
/// gets an equal share left to right, widened so neighbours overlap, and the machine gunner the whole front. Each member
/// takes its fire area when the command reaches it. The leader gives it on its own when it learns of a new enemy; given
/// from outside it distributes fire the same way. Accepted only by the leader of a squad; the leader keeps its order.
/// </summary>
public sealed record DirectSquadFire : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(DirectSquadFire));
    }
}

/// <summary>
/// A squad order (backlog 0004 S5b): the squad leader ends the fire distribution. Members drop their fire areas when the
/// command reaches them and fire only back at their own attackers until a new distribution. Accepted only by the leader
/// of a squad; the leader keeps its order.
/// </summary>
public sealed record SquadCeaseFire : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SquadCeaseFire));
    }
}
