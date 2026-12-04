namespace PlayState.Core.Editing;

/// <summary>
/// A transition connected to the state being added or edited. The state
/// passed separately is one endpoint; <see cref="Other"/> names the state at
/// the other end. The DSL source remains the source of truth.
/// </summary>
public sealed record StateTransitionEdit
{
    /// <summary>Name of the existing state at the other end.</summary>
    public string Other { get; init; } = string.Empty;

    /// <summary>Triggering event; empty/whitespace means an epsilon transition.</summary>
    public string? Event { get; init; }

    /// <summary>Optional guard text (already without brackets).</summary>
    public string? Guard { get; init; }

    /// <summary>Optional action text (already without the slash).</summary>
    public string? Action { get; init; }

    /// <summary>
    /// Direction. <c>false</c>: new -&gt; other. <c>true</c>: other -&gt; new.
    /// </summary>
    public bool Incoming { get; init; }
}
