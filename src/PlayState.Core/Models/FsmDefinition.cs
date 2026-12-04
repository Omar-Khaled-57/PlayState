namespace PlayState.Core.Models;

/// <summary>
/// Parsed machine: name, initial state, declared states, and transitions.
/// Platform-neutral (no WPF). Derived at runtime from DSL source; never persisted.
/// </summary>
public sealed class FsmDefinition
{
    /// <summary>Machine name from `fsm &lt;name&gt; {`.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Target of `[*] --> X`; null when missing/undeclared (a parse error).</summary>
    public string? InitialState { get; init; }

    /// <summary>Declared states, in source order.</summary>
    public IReadOnlyList<StateDefinition> States { get; init; } = Array.Empty<StateDefinition>();

    /// <summary>Transitions, in source order; first match wins at runtime.</summary>
    public IReadOnlyList<TransitionDefinition> Transitions { get; init; } = Array.Empty<TransitionDefinition>();
}

/// <summary>A single declared state.</summary>
public sealed class StateDefinition
{
    /// <summary>State name (`[A-Za-z_][A-Za-z0-9_]*`).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Optional quoted description (`state X: "..."`, straight or curly quotes).</summary>
    public string? Description { get; init; }

    /// <summary>`entry / ...` actions, in order; recorded, not executed.</summary>
    public IReadOnlyList<string> EntryActions { get; init; } = Array.Empty<string>();

    /// <summary>`exit / ...` actions, in order; recorded, not executed.</summary>
    public IReadOnlyList<string> ExitActions { get; init; } = Array.Empty<string>();
}

/// <summary>A single transition `From --> To : event [guard] / action`.</summary>
public sealed class TransitionDefinition
{
    /// <summary>Source state name.</summary>
    public string From { get; init; } = string.Empty;

    /// <summary>Target state name.</summary>
    public string To { get; init; } = string.Empty;

    /// <summary>Trigger event; null/empty = eventless (ε) transition. Matched case-sensitively.</summary>
    public string? Event { get; init; }

    /// <summary>Optional `[condition]` after the event; recorded, not evaluated.</summary>
    public string? Guard { get; init; }

    /// <summary>Optional `/ action` text; recorded, not executed.</summary>
    public string? Action { get; init; }

    /// <summary>1-based source line the transition appeared on (for diagnostics).</summary>
    public int Line { get; init; }
}
