namespace Twin.Sim.Platoons;

/// <summary>Checks a <see cref="PlatoonDefinition"/> against the simulation before it is formed (backlog 0025).</summary>
internal static class PlatoonValidator
{
    /// <summary>Throws <see cref="ArgumentException"/> if the platoon is invalid.</summary>
    internal static void Validate(Simulation simulation, PlatoonDefinition definition)
    {
        static ArgumentException Invalid(PlatoonDefinition d, string why) => new($"Platoon '{d.Id}': {why}", nameof(definition));

        if (string.IsNullOrWhiteSpace(definition.Id))
        {
            throw new ArgumentException("A platoon needs an id.", nameof(definition));
        }

        if (simulation.HasPlatoon(definition.Id))
        {
            throw Invalid(definition, "a platoon with this id already exists.");
        }

        if (simulation.HasSquad(definition.Id))
        {
            throw Invalid(definition, "a squad has this id; the event log tells them apart only by the field.");
        }

        if (!Enum.IsDefined(definition.Formation))
        {
            throw Invalid(definition, $"unknown formation {definition.Formation}.");
        }

        if (definition.LeaderGroup is null || definition.Squads is null)
        {
            throw Invalid(definition, "a platoon needs a leader group and a list of squads.");
        }

        var units = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var member in definition.LeaderGroup)
        {
            if (member is null || !Enum.IsDefined(member.Role))
            {
                throw Invalid(definition, "a leader-group member is missing or has an unknown role.");
            }

            if (!units.Add(member.UnitId))
            {
                throw Invalid(definition, $"'{member.UnitId}' is listed twice.");
            }

            if (!simulation.TryGetUnit(member.UnitId, out _))
            {
                throw Invalid(definition, $"no unit with id '{member.UnitId}'.");
            }

            if (simulation.SquadOf(member.UnitId) is { } squad)
            {
                throw Invalid(definition, $"'{member.UnitId}' is a member of squad '{squad.Id}'.");
            }

            if (simulation.PlatoonOfUnit(member.UnitId) is { } other)
            {
                throw Invalid(definition, $"'{member.UnitId}' is already in platoon '{other.Id}'.");
            }
        }

        if (definition.LeaderGroup.Count(m => m.Role == PlatoonRole.PlatoonLeader) != 1)
        {
            throw Invalid(definition, "a platoon needs exactly one platoon leader.");
        }

        var squads = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var squadId in definition.Squads)
        {
            if (squadId is null || !simulation.HasSquad(squadId))
            {
                throw Invalid(definition, $"no squad with id '{squadId}'.");
            }

            if (!squads.Add(squadId))
            {
                throw Invalid(definition, $"squad '{squadId}' is listed twice.");
            }

            if (simulation.PlatoonOfSquad(squadId) is { } other)
            {
                throw Invalid(definition, $"squad '{squadId}' is already in platoon '{other.Id}'.");
            }
        }
    }
}
