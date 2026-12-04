namespace PlayState.Core.Models;

/// <summary>
/// A saved machine. The DSL source text is the source of truth; the parsed
/// model is always derived from it at runtime.
/// </summary>
public sealed class FsmDocument
{
    /// <summary>Stable machine id (GUID); preserved across renames/edits.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Display name in the machine selector; unique; need not match the DSL `fsm` header.</summary>
    public string Name { get; set; } = "Untitled";

    /// <summary>DSL source text — the source of truth; parsed model derived at runtime.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>UTC timestamp refreshed on edit.</summary>
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Optional state-name → color (`#RRGGBB`) for graph cards + highlights; custom colors kept.</summary>
    public Dictionary<string, string> StateColors { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Optional state-name → canvas `{x,y}` for dragged states; absent = layered auto-layout.</summary>
    public Dictionary<string, StatePosition> StatePositions { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Saved auto-cycle name → comma-separated events; `name:` prefix in label; case-insensitive keys.</summary>
    public Dictionary<string, string> SavedEventCycles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a generated `Default flow` cycle was seeded; deleted one isn't restored.</summary>
    public bool DefaultEventCycleSeeded { get; set; }

    /// <summary>Whether built-in example routes were seeded for this built-in machine; once only.</summary>
    public bool ExampleEventRoutesSeeded { get; set; }
}
