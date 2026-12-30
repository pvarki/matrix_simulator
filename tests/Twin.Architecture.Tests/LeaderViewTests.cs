using System.Reflection;
using System.Runtime.CompilerServices;

namespace Twin.Architecture.Tests;

/// <summary>
/// The shape of the platoon leader's view (backlog 0024, "The leader view", agreed on PR #120 and PR #121): what the
/// situation estimate and the execution monitor of backlog 0026 read. How the view is filled from the squads' reports
/// has scenario tests of its own.
/// Types are looked up by name, so a missing type fails these tests and not the build. That the view holds no truth type
/// is checked by <see cref="BeliefBoundaryTests"/>, which covers the whole <c>Twin.Sim.Decisions</c> namespace.
/// </summary>
public class LeaderViewTests
{
    private const string Decisions = "Twin.Sim.Decisions.";

    [Fact]
    public void ILeaderView_is_an_agent_view_that_also_gives_the_squads()
    {
        var view = RequiredType("ILeaderView");

        Assert.True(view.IsInterface && view.IsPublic, "ILeaderView must be a public interface.");
        Assert.Contains(RequiredType("IAgentView"), view.GetInterfaces()); // Contacts, own position and time come from it
        AssertProperty(view, "Squads", typeof(IReadOnlyList<>).MakeGenericType(RequiredType("SquadReport")));
    }

    [Fact]
    public void SquadReport_names_the_squad_and_its_leader()
    {
        var report = RequiredRecord("SquadReport");

        AssertProperty(report, "SquadId", typeof(string));
        AssertProperty(report, "LeaderId", typeof(string));
    }

    /// <summary>
    /// The six parts of a situation report: position, enemy, own action, own state, ammunition, able or not. Each has the
    /// time the squad leader said it (PR #121), so a later source can update one part alone. Null until it is reported.
    /// </summary>
    [Fact]
    public void SquadReport_holds_each_part_with_the_time_it_was_said()
    {
        var report = RequiredRecord("SquadReport");

        AssertProperty(report, "Position", typeof(Twin.Sim.Geometry.Vec2?));
        AssertProperty(report, "PositionAt", typeof(double?));
        AssertProperty(report, "Contact", NullableOf("SquadContact"));
        AssertProperty(report, "Enemy", RequiredRecord("SquadEnemyEstimate"));
        AssertProperty(report, "EnemyAt", typeof(double?));
        AssertProperty(report, "Stage", RequiredType("SquadStage"));
        AssertProperty(report, "StageAt", typeof(double?));
        AssertProperty(report, "Strength", RequiredRecord("SquadStrength"));
        AssertProperty(report, "StrengthAt", typeof(double?));
        AssertProperty(report, "Ammunition", NullableOf("AmmunitionColour"));
        AssertProperty(report, "AmmunitionAt", typeof(double?));
        AssertProperty(report, "CanCarryOut", typeof(bool?));
        AssertProperty(report, "CanCarryOutAt", typeof(double?));
    }

    [Fact]
    public void SquadReport_has_the_time_the_last_report_reached_the_platoon_leader()
    {
        AssertProperty(RequiredRecord("SquadReport"), "ReportedAt", typeof(double?));
    }

    /// <summary>The order id ties the stage to a plan step (PR #120); the task is the order's type name.</summary>
    [Fact]
    public void SquadReport_names_the_order_its_stage_is_about()
    {
        var report = RequiredRecord("SquadReport");

        AssertProperty(report, "OrderId", typeof(int?));
        AssertProperty(report, "Task", typeof(string));
    }

    /// <summary>
    /// An order the squad broke off before finishing it is <c>Interrupted</c>, not <c>Done</c> (developer, 2026-12-30), so
    /// the monitor reads from the stage alone whether a step succeeded.
    /// </summary>
    [Fact]
    public void SquadStage_starts_from_no_report_and_tells_a_finished_order_from_an_interrupted_one()
    {
        AssertEnum(
            "SquadStage", "NoReport", "Starting", "Underway", "Done", "Interrupted", "Halted", "HoldsLevel", "CannotMove");
    }

    [Fact]
    public void SquadContact_tells_no_contact_reconnaissance_and_combat_apart()
    {
        AssertEnum("SquadContact", "None", "Reconnaissance", "Combat");
    }

    [Fact]
    public void AmmunitionColour_has_the_four_colours_of_the_situation_report()
    {
        AssertEnum("AmmunitionColour", "Green", "Yellow", "Red", "Black");
    }

    [Fact]
    public void SquadStrength_counts_the_fit_the_wounded_and_the_killed()
    {
        var strength = RequiredRecord("SquadStrength");

        AssertProperty(strength, "Fit", typeof(int));
        AssertProperty(strength, "Wounded", typeof(int));
        AssertProperty(strength, "Killed", typeof(int));
    }

    /// <summary>The contact ids tie the estimate to the view's own contacts (Hugo, PR #120).</summary>
    [Fact]
    public void SquadEnemyEstimate_names_the_contacts_it_is_about()
    {
        var estimate = RequiredRecord("SquadEnemyEstimate");

        AssertProperty(estimate, "Fighters", typeof(int));
        AssertProperty(estimate, "HeavyMachineGun", typeof(bool));
        AssertProperty(estimate, "Strong", typeof(bool));
        AssertProperty(estimate, "ContactIds", typeof(IReadOnlyList<string>));
    }

    /// <summary>
    /// A squad that ends one order and starts the next before the leader looks would overwrite its stage, so the last ended
    /// order is kept beside it, with both times (Hugo, PR #120 and PR #121).
    /// </summary>
    [Fact]
    public void SquadReport_keeps_the_last_ended_order_with_its_end_and_both_times()
    {
        var ended = RequiredRecord("EndedOrder");

        AssertProperty(RequiredRecord("SquadReport"), "LastEnded", ended);
        AssertProperty(ended, "OrderId", typeof(int));
        AssertProperty(ended, "End", RequiredType("OrderEnd"));
        AssertProperty(ended, "SaidAt", typeof(double));
        AssertProperty(ended, "ReportedAt", typeof(double));
    }

    /// <summary>How an advance ends today (<c>AdvanceEndReason</c>), and <c>Arrived</c> for a movement order.</summary>
    [Fact]
    public void OrderEnd_names_how_an_order_ended()
    {
        AssertEnum("OrderEnd", "Arrived", "ObjectiveHeld", "AssaultDistance", "EnemyDefeated", "EnemyStrong", "ContactBroken", "NewOrder");
    }

    /// <summary>
    /// An order the squad never took up is not a <c>LastEnded</c>, so it has a place of its own, with the order's id, why,
    /// and both times (Hugo, PR #171). The monitor of backlog 0026 fails the step the id belongs to.
    /// </summary>
    [Fact]
    public void SquadReport_keeps_the_last_order_the_squad_did_not_take_up_with_the_reason_and_both_times()
    {
        var notTaken = RequiredRecord("OrderNotTaken");

        AssertProperty(RequiredRecord("SquadReport"), "LastNotTaken", notTaken);
        AssertProperty(notTaken, "OrderId", typeof(int));
        AssertProperty(notTaken, "Reason", RequiredType("OrderNotTakenReason"));
        AssertProperty(notTaken, "Rejection", typeof(Twin.Sim.Orders.OrderRejectionReason?)); // only for a refused order
        AssertProperty(notTaken, "SaidAt", typeof(double));
        AssertProperty(notTaken, "ReportedAt", typeof(double));
    }

    /// <summary>
    /// Refused on arrival or after a wait; still waiting for a drill at the time limit; cancelled by a person's order
    /// (backlog 0025). An order replaced by a newer one from the platoon leader is not here: it gave the newer one itself.
    /// </summary>
    [Fact]
    public void OrderNotTakenReason_names_why_a_squad_did_not_take_up_an_order()
    {
        AssertEnum("OrderNotTakenReason", "Refused", "WaitTimedOut", "CancelledByPerson");
    }

    /// <summary>A squad that has not reported is in the view and says so; it is never missing (Hugo, PR #120).</summary>
    [Fact]
    public void A_squad_that_has_not_reported_has_the_stage_no_report_and_no_other_part()
    {
        var type = RequiredRecord("SquadReport");
        var create = type.GetMethod("NoReport", BindingFlags.Public | BindingFlags.Static, [typeof(string), typeof(string)]);
        Assert.True(create is not null, "SquadReport.NoReport(string squadId, string leaderId) is missing.");

        var report = create.Invoke(null, ["s1", "rj1"]);

        var set = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => (p.Name, Value: p.GetValue(report)))
            .Where(p => p.Value is not null)
            .Select(p => $"{p.Name}={p.Value}")
            .Order(StringComparer.Ordinal);
        Assert.Equal(["LeaderId=rj1", "SquadId=s1", "Stage=NoReport"], set);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------

    private static Type RequiredType(string name) =>
        typeof(Twin.Sim.Simulation).Assembly.GetType(Decisions + name)
        ?? throw new Xunit.Sdk.XunitException($"{Decisions}{name} does not exist in Twin.Sim (backlog 0024).");

    /// <summary>A public sealed record that no one can change after it is made: its setters are init-only.</summary>
    private static Type RequiredRecord(string name)
    {
        var type = RequiredType(name);
        Assert.True(type.IsPublic && type.IsSealed, $"{name} must be public and sealed.");
        Assert.True(type.GetMethod("<Clone>$") is not null, $"{name} must be a record class."); // compiler-generated for records
        var changeable = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true } set &&
                !set.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)))
            .Select(p => p.Name)
            .ToList();
        Assert.True(changeable.Count == 0, $"{name} must be read-only; make these init-only: {string.Join(", ", changeable)}.");
        return type;
    }

    private static Type NullableOf(string name) => typeof(Nullable<>).MakeGenericType(RequiredType(name));

    private static void AssertEnum(string name, params string[] values)
    {
        var type = RequiredType(name);
        Assert.True(type.IsEnum && type.IsPublic, $"{name} must be a public enum.");
        Assert.Equal(values, Enum.GetNames(type));
    }

    private static void AssertProperty(Type type, string name, Type expected)
    {
        var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        Assert.True(property is not null, $"{type.Name}.{name} is missing.");
        Assert.True(property.PropertyType == expected, $"{type.Name}.{name} is {property.PropertyType}, expected {expected}.");
    }
}
