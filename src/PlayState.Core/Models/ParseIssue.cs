namespace PlayState.Core.Models;

public enum ParseIssueSeverity
{
    Error,
    Warning
}

public sealed class ParseIssue
{
    public ParseIssueSeverity Severity { get; init; } = ParseIssueSeverity.Error;
    public string Message { get; init; } = string.Empty;
    public int Line { get; init; }
    public int Column { get; init; }

    public override string ToString() => $"{Severity} at {Line}:{Column} — {Message}";
}

public sealed class ParseResult
{
    public FsmDefinition? Definition { get; init; }
    public IReadOnlyList<ParseIssue> Issues { get; init; } = Array.Empty<ParseIssue>();
    public bool Success => Definition is not null && Issues.All(issue => issue.Severity != ParseIssueSeverity.Error);
}
