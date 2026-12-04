using System.Text.RegularExpressions;
using PlayState.Core.Models;

namespace PlayState.Core.Parsing;

/// <summary>
/// Line-oriented regex matcher for the Oxidate-inspired DSL subset
/// used by PlayState. It deliberately returns issues instead of throwing so
/// the editor can show live feedback while the user is still typing.
/// </summary>
public sealed class FsmParser
{
    private static readonly Regex HeaderRegex = new(
        @"^\s*fsm\s+([A-Za-z_][A-Za-z0-9_]*)\s*\{\s*$", RegexOptions.Compiled);

    private static readonly Regex InitialRegex = new(
        @"^\s*\[\*\]\s*-->\s*([A-Za-z_][A-Za-z0-9_]*)\s*$", RegexOptions.Compiled);

    private static readonly Regex StateRegex = new(
        @"^\s*state\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?::\s*(?:""([^""]*)""|\u201c([^\u201d]*)\u201d))?\s*(\{)?\s*$",
        RegexOptions.Compiled);

    private static readonly Regex ActionRegex = new(
        @"^\s*(entry|exit)\s*/\s*(.+?)\s*$", RegexOptions.Compiled);

    private static readonly Regex TransitionRegex = new(
        @"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*-->\s*([A-Za-z_][A-Za-z0-9_]*)\s*(?::\s*(.*?))?\s*$",
        RegexOptions.Compiled);

    private static readonly Regex GuardRegex = new(@"\[([^\]]*)\]", RegexOptions.Compiled);

    /// <summary>
    /// Parses DSL `source` into an `FsmDefinition` plus ordered `ParseIssue`s.
    /// Never throws; `Success` requires a machine and no error-severity issue.
    /// Tolerates `//` comments, blank lines, CRLF/CR/LF, leading whitespace;
    /// accepts straight + curly-quoted state descriptions; allows eventless
    /// transitions and `/ action` after `[guard]`; rejects trailing content.
    /// </summary>
    public ParseResult Parse(string? source)
    {
        var issues = new List<ParseIssue>();
        if (string.IsNullOrWhiteSpace(source))
        {
            issues.Add(Issue("FSM source is empty.", 1, 1));
            return new ParseResult { Issues = issues };
        }

        var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var headerIndex = -1;
        string machineName = string.Empty;

        for (var i = 0; i < lines.Length; i++)
        {
            var match = HeaderRegex.Match(lines[i]);
            if (!match.Success)
            {
                var trimmed = lines[i].Trim();
                if (trimmed.Length > 0 && !trimmed.StartsWith("//", StringComparison.Ordinal))
                {
                    issues.Add(Issue("Unexpected content before the machine header.", i + 1, ColumnOf(lines[i])));
                    break;
                }

                continue;
            }

            headerIndex = i;
            machineName = match.Groups[1].Value;
            break;
        }

        if (headerIndex < 0)
        {
            issues.Add(Issue("Expected a header like: fsm MachineName {", 1, 1));
            return new ParseResult { Issues = issues };
        }

        var states = new List<(StateDefinition State, int Line, int Column)>();
        var transitions = new List<(TransitionDefinition Transition, int FromColumn, int ToColumn)>();
        string? initialState = null;
        var initialLine = 0;
        var initialColumn = 1;

        PendingState? pending = null;
        var machineClosed = false;
        var closingLine = 0;

        for (var i = headerIndex + 1; i < lines.Length; i++)
        {
            var lineNumber = i + 1;
            var raw = lines[i];
            var trimmed = raw.Trim();

            if (trimmed.Length == 0 || trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            if (pending is not null)
            {
                if (trimmed == "}")
                {
                    states.Add((pending.ToDefinition(), pending.Line, pending.Column));
                    pending = null;
                    continue;
                }

                var actionMatch = ActionRegex.Match(trimmed);
                if (actionMatch.Success)
                {
                    var action = actionMatch.Groups[2].Value.Trim();
                    if (actionMatch.Groups[1].Value.Equals("entry", StringComparison.OrdinalIgnoreCase))
                    {
                        pending.EntryActions.Add(action);
                    }
                    else
                    {
                        pending.ExitActions.Add(action);
                    }

                    continue;
                }

                issues.Add(Issue("Expected an entry/exit action or a closing '}' inside the state block.", lineNumber, ColumnOf(raw)));
                continue;
            }

            if (trimmed == "}")
            {
                machineClosed = true;
                closingLine = lineNumber;
                break;
            }

            var initialMatch = InitialRegex.Match(raw);
            if (initialMatch.Success)
            {
                if (initialState is not null)
                {
                    issues.Add(Issue("Only one initial state is allowed.", lineNumber, ColumnOf(raw)));
                }
                else
                {
                    var name = initialMatch.Groups[1].Value;
                    initialState = name;
                    initialLine = lineNumber;
                    initialColumn = ColumnOfToken(raw, name);
                }

                continue;
            }

            var stateMatch = StateRegex.Match(raw);
            if (stateMatch.Success)
            {
                var name = stateMatch.Groups[1].Value;
                var quotedDescription = stateMatch.Groups[2].Success
                    ? stateMatch.Groups[2].Value
                    : stateMatch.Groups[3].Value;
                var description = string.IsNullOrWhiteSpace(quotedDescription)
                    ? null
                    : quotedDescription.Trim();

                var nameColumn = ColumnOfToken(raw, name);
                if (stateMatch.Groups[4].Success)
                {
                    pending = new PendingState(name, description, lineNumber, nameColumn);
                }
                else
                {
                    states.Add((new StateDefinition { Name = name, Description = description }, lineNumber, nameColumn));
                }

                continue;
            }

            var transitionMatch = TransitionRegex.Match(raw);
            if (transitionMatch.Success)
            {
                var from = transitionMatch.Groups[1].Value;
                var to = transitionMatch.Groups[2].Value;
                var tail = transitionMatch.Groups[3].Success ? transitionMatch.Groups[3].Value : string.Empty;
                var (eventName, guard, action, tailError) = ParseTransitionTail(tail);
                if (tailError is not null)
                {
                    issues.Add(Issue(tailError, lineNumber, ColumnOf(raw)));
                }

                var arrow = raw.IndexOf("-->", StringComparison.Ordinal);
                transitions.Add((
                    new TransitionDefinition
                    {
                        From = from,
                        To = to,
                        Event = eventName,
                        Guard = guard,
                        Action = action,
                        Line = lineNumber
                    },
                    ColumnOfToken(raw, from),
                    ColumnOfToken(raw, to, arrow < 0 ? 0 : arrow + 3)));

                continue;
            }

            issues.Add(Issue("Unrecognised statement.", lineNumber, ColumnOf(raw)));
        }

        if (pending is not null)
        {
            issues.Add(Issue($"State '{pending.Name}' is missing a closing '}}'.", pending.Line, pending.Column));
            states.Add((pending.ToDefinition(), pending.Line, pending.Column));
        }

        if (!machineClosed)
        {
            var lastContentIndex = Array.FindLastIndex(lines, line =>
            {
                var trimmed = line.Trim();
                return trimmed.Length > 0 && !trimmed.StartsWith("//", StringComparison.Ordinal);
            });
            var closeLine = lastContentIndex < 0 ? headerIndex : lastContentIndex;
            var closeColumn = lastContentIndex < 0 ? 1 : ColumnOf(lines[lastContentIndex]);
            issues.Add(Issue($"Machine '{machineName}' is missing a closing '}}'.", closeLine + 1, closeColumn));
        }
        else
        {
            for (var i = closingLine; i < lines.Length; i++)
            {
                var trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                issues.Add(Issue("Unexpected content after the machine's closing '}'.", i + 1, ColumnOf(lines[i])));
                break;
            }
        }

        var knownStates = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (state, line, column) in states)
        {
            if (!knownStates.TryAdd(state.Name, line))
            {
                issues.Add(Issue($"Duplicate state '{state.Name}'.", line, column));
            }
        }

        if (initialState is null)
        {
            issues.Add(Issue("Missing initial state. Add: [*] --> StateName", headerIndex + 1, 1));
        }
        else if (!knownStates.ContainsKey(initialState))
        {
            issues.Add(Issue($"Initial state '{initialState}' is not declared.", initialLine, initialColumn));
        }

        foreach (var (transition, fromColumn, toColumn) in transitions)
        {
            if (!knownStates.ContainsKey(transition.From))
            {
                issues.Add(Issue($"Unknown source state '{transition.From}'.", transition.Line, fromColumn));
            }

            if (!knownStates.ContainsKey(transition.To))
            {
                issues.Add(Issue($"Unknown target state '{transition.To}'.", transition.Line, toColumn));
            }
        }

        var definition = new FsmDefinition
        {
            Name = machineName,
            InitialState = initialState,
            States = states.Select(item => item.State).ToArray(),
            Transitions = transitions.Select(item => item.Transition).ToArray()
        };

        return new ParseResult { Definition = definition, Issues = issues.OrderBy(issue => issue.Line).ToArray() };
    }

    private static (string? Event, string? Guard, string? Action, string? Error) ParseTransitionTail(string tail)
    {
        // Split the action before looking for a guard. Brackets in action text
        // such as set(items[0]) are not guards and must not be consumed.
        string? action = null;
        var eventPart = tail;
        var depth = 0;
        for (var i = 0; i < tail.Length; i++)
        {
            switch (tail[i])
            {
                case '[':
                    depth++;
                    break;
                case ']':
                    depth = Math.Max(0, depth - 1);
                    break;
                case '/' when depth == 0:
                    action = tail[(i + 1)..].Trim();
                    eventPart = tail[..i];
                    i = tail.Length;
                    break;
            }
        }

        string? guard = null;
        string? error = null;
        var guardMatch = GuardRegex.Match(eventPart);
        if (guardMatch.Success)
        {
            guard = guardMatch.Groups[1].Value.Trim();
            var before = eventPart[..guardMatch.Index].Trim();
            var after = eventPart[(guardMatch.Index + guardMatch.Length)..].Trim();
            if (after.Length > 0 || before.Contains('[') || before.Contains(']'))
            {
                error = "Only one guard is allowed after the event.";
            }
            else if (guard.Length == 0)
            {
                error = "Guard condition cannot be empty.";
            }

            eventPart = before;
        }
        else if (eventPart.Contains('[') || eventPart.Contains(']'))
        {
            error = "Malformed guard. Use [condition] once after the event.";
        }

        eventPart = eventPart.Trim();
        return (
            eventPart.Length == 0 ? null : eventPart,
            string.IsNullOrEmpty(guard) ? null : guard,
            string.IsNullOrEmpty(action) ? null : action,
            error);
    }

    private static ParseIssue Issue(string message, int line, int column) => new()
    {
        Severity = ParseIssueSeverity.Error,
        Message = message,
        Line = line,
        Column = column
    };

    private static int ColumnOf(string line) => line.Length - line.TrimStart().Length + 1;

    private static int ColumnOfToken(string line, string token, int startIndex = 0)
    {
        if (startIndex < 0 || startIndex >= line.Length)
        {
            return 1;
        }

        var pattern = $@"(?<![A-Za-z0-9_]){Regex.Escape(token)}(?![A-Za-z0-9_])";
        var match = Regex.Match(line[startIndex..], pattern);
        return match.Success ? startIndex + match.Index + 1 : startIndex + 1;
    }

    private sealed class PendingState
    {
        public PendingState(string name, string? description, int line, int column)
        {
            Name = name;
            Description = description;
            Line = line;
            Column = column;
        }

        public string Name { get; }
        public string? Description { get; }
        public int Line { get; }
        public int Column { get; }
        public List<string> EntryActions { get; } = new();
        public List<string> ExitActions { get; } = new();

        public StateDefinition ToDefinition() => new()
        {
            Name = Name,
            Description = Description,
            EntryActions = EntryActions.ToArray(),
            ExitActions = ExitActions.ToArray()
        };
    }
}
