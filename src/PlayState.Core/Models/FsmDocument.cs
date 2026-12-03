namespace PlayState.Core.Models;

/// <summary>
/// A saved machine. The DSL source text is the source of truth; the parsed
/// model is always derived from it at runtime.
/// </summary>
public sealed class FsmDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled";
    public string Source { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Dictionary<string, string> StateColors { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, StatePosition> StatePositions { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> SavedEventCycles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool DefaultEventCycleSeeded { get; set; }
    public bool ExampleEventRoutesSeeded { get; set; }
}
