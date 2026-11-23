using System.Diagnostics.CodeAnalysis;

namespace Twin.Sim.Decisions.Planning;

/// <summary>
/// One fact of a planning state: a predicate and its arguments, for example <c>at(s2, line)</c> (backlog 0023).
/// A value: two facts with the same predicate and arguments are equal.
/// </summary>
public sealed class PlanFact : IEquatable<PlanFact>
{
    private readonly string _text;

    private PlanFact(string predicate, string[] arguments)
    {
        Predicate = predicate;
        Arguments = Array.AsReadOnly(arguments);
        _text = PlanText.Format(predicate, arguments);
        Key = PlanText.Key(predicate, arguments);
    }

    /// <summary>The predicate, for example <c>at</c>.</summary>
    public string Predicate { get; }

    /// <summary>The arguments, in order.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>The predicate and arguments as one string that no other fact shares.</summary>
    internal string Key { get; }

    /// <summary>A fact with this predicate and these arguments.</summary>
    public static PlanFact Of(string predicate, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(arguments);
        return new PlanFact(predicate, [.. arguments]);
    }

    /// <inheritdoc/>
    public bool Equals(PlanFact? other) => other is not null && string.Equals(Key, other.Key, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as PlanFact);

    /// <inheritdoc/>
    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs",
        Justification = "For callers' hash containers; Twin.Sim keeps these in sorted sets, so no order depends on it (ADR 0005).")]
    public override int GetHashCode() => Key.GetHashCode(StringComparison.Ordinal);

    /// <summary>The fact as text: <c>at(s2, line)</c>.</summary>
    public override string ToString() => _text;
}

/// <summary>
/// A task to plan: a name and its arguments, for example <c>attack(E)</c> (backlog 0023). A value, like
/// <see cref="PlanFact"/>.
/// </summary>
public sealed class PlanTask : IEquatable<PlanTask>
{
    private readonly string _text;
    private readonly string _key;

    private PlanTask(string name, string[] arguments)
    {
        Name = name;
        Arguments = Array.AsReadOnly(arguments);
        _text = PlanText.Format(name, arguments);
        _key = PlanText.Key(name, arguments);
    }

    /// <summary>The task's name; operators and methods are found by it.</summary>
    public string Name { get; }

    /// <summary>The arguments, in order.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>A task with this name and these arguments.</summary>
    public static PlanTask Of(string name, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(arguments);
        return new PlanTask(name, [.. arguments]);
    }

    /// <inheritdoc/>
    public bool Equals(PlanTask? other) => other is not null && string.Equals(_key, other._key, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as PlanTask);

    /// <inheritdoc/>
    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs",
        Justification = "For callers' hash containers; Twin.Sim keeps these in sorted sets, so no order depends on it (ADR 0005).")]
    public override int GetHashCode() => _key.GetHashCode(StringComparison.Ordinal);

    /// <summary>The task as text: <c>attack(E)</c>.</summary>
    public override string ToString() => _text;
}

/// <summary>The text and the key of a name with arguments, shared by facts and tasks.</summary>
internal static class PlanText
{
    public static string Format(string name, string[] arguments) => $"{name}({string.Join(", ", arguments)})";

    // A separator that no name holds, so at("s2, line") and at("s2", "line") stay different.
    public static string Key(string name, string[] arguments) => string.Join('\u001f', arguments.Prepend(name));
}
