namespace PlayState.Core.Models;

public enum SimulationLogKind
{
    Info,
    Transition,
    Ignored,
    Action,
    Guard
}

public sealed class SimulationLogEntry
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public SimulationLogKind Kind { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? FromState { get; init; }
    public string? ToState { get; init; }
    public string? EventName { get; init; }

    /// <summary>Identity of the transition that produced this entry, so the
    /// graph can glow the exact connector when several share from/to/event.
    /// </summary>
    public string? Guard { get; init; }
    public string? Action { get; init; }
}
