namespace PlayState.Core.Models;

/// <summary>How severe a <see cref="ParseIssue"/> is. Only `Error` makes <see cref="ParseResult.Success"/> false.</summary>
public enum ParseIssueSeverity
{
    /// <summary>Blocks parsing success; machine may still be returned for inspection.</summary>
    Error,

    /// <summary>Advisory; does not by itself fail parsing.</summary>
    Warning
}

/// <summary>One diagnostic from <c>FsmParser</c>: what is wrong and where (1-based line + column).</summary>
public sealed class ParseIssue
{
    /// <summary>Severity; default <see cref="ParseIssueSeverity.Error"/>.</summary>
    public ParseIssueSeverity Severity { get; init; } = ParseIssueSeverity.Error;

    /// <summary>Human-readable description.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>1-based source line.</summary>
    public int Line { get; init; }

    /// <summary>1-based source column.</summary>
    public int Column { get; init; }

    public override string ToString() => $"{Severity} at {Line}:{Column} — {Message}";
}

/// <summary>Result of parsing DSL source: a (possibly partial) machine plus all diagnostics.</summary>
public sealed class ParseResult
{
    /// <summary>Parsed machine, or null if none could be built; may still be present alongside errors.</summary>
    public FsmDefinition? Definition { get; init; }

    /// <summary>All issues, ordered by line.</summary>
    public IReadOnlyList<ParseIssue> Issues { get; init; } = Array.Empty<ParseIssue>();

    /// <summary>True when a machine exists and no `Error`-severity issue was produced. Never throws.</summary>
    public bool Success => Definition is not null && Issues.All(issue => issue.Severity != ParseIssueSeverity.Error);
}
