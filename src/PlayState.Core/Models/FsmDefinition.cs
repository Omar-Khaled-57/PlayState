namespace PlayState.Core.Models;

public sealed class FsmDefinition
{
    public string Name { get; init; } = string.Empty;
    public string? InitialState { get; init; }
    public IReadOnlyList<StateDefinition> States { get; init; } = Array.Empty<StateDefinition>();
    public IReadOnlyList<TransitionDefinition> Transitions { get; init; } = Array.Empty<TransitionDefinition>();
}

public sealed class StateDefinition
{
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public IReadOnlyList<string> EntryActions { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExitActions { get; init; } = Array.Empty<string>();
}

public sealed class TransitionDefinition
{
    public string From { get; init; } = string.Empty;
    public string To { get; init; } = string.Empty;
    public string? Event { get; init; }
    public string? Guard { get; init; }
    public string? Action { get; init; }
    public int Line { get; init; }
}
