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

    public bool MakeInitial { get; init; }
}
