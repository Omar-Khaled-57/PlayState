namespace PlayState.Core.Editing;

/// <summary>
/// The editable parts of a state declaration. The DSL source remains the
/// source of truth; this value object is only used while a GUI edit is being
/// prepared.
/// </summary>
public sealed class StateEdit
{
    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public IReadOnlyList<string> EntryActions { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> ExitActions { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Transitions connected to this state. Added states use these as their
    /// initial connections. Updates replace existing connections only when
    /// <see cref="ReplaceTransitions"/> is true.
    /// </summary>
    public IReadOnlyList<StateTransitionEdit> Transitions { get; init; } = Array.Empty<StateTransitionEdit>();

    /// <summary>Whether an update should replace the state's existing transitions.</summary>
    public bool ReplaceTransitions { get; init; }

    public bool MakeInitial { get; init; }
}
