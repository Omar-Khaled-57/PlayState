using System.Text.RegularExpressions;

namespace PlayState.Core.Editing;

/// <summary>
/// Line-oriented mutations for the DSL source. These helpers deliberately
/// rewrite only the declarations owned by the graphical state editor so that
/// hand-written formatting and comments elsewhere in the file survive.
/// </summary>
public sealed class FsmSourceEditor
{
    private static readonly Regex HeaderRegex = new(
        @"^\s*fsm\s+([A-Za-z_][A-Za-z0-9_]*)\s*\{\s*$", RegexOptions.Compiled);

    private static readonly Regex InitialRegex = new(
        @"^\s*\[\*\]\s*-->\s*([A-Za-z_][A-Za-z0-9_]*)\s*$", RegexOptions.Compiled);

    private static readonly Regex StateRegex = new(
        @"^\s*state\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?::\s*(?:""([^""]*)""|\u201c([^\u201d]*)\u201d))?\s*(\{)?\s*$",
        RegexOptions.Compiled);

    private static readonly Regex TransitionRegex = new(
        @"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*-->\s*([A-Za-z_][A-Za-z0-9_]*)\s*(?::\s*(.*?))?\s*$",
        RegexOptions.Compiled);

    private static readonly Regex NameRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    public string AddState(string source, StateEdit edit)
    {
        Validate(edit);

        var (lines, newLine) = Split(source);
        var header = FindHeader(lines);
        var close = FindMachineClose(lines, header);
        var states = FindStates(lines, header, close);

        if (states.Any(state => string.Equals(state.Name, edit.Name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"A state named '{edit.Name}' already exists.");
        }

        var hadInitial = FindInitialName(lines, header, close) is not null;
        var indent = states.Count > 0 ? IndentOf(lines[states[0].Start]) : GuessIndent(lines, header);
        var block = BuildStateLines(indent, edit);
        if (close > 0 && lines[close - 1].Trim().Length > 0)
        {
            block.Insert(0, string.Empty);
        }

        lines.InsertRange(close, block);

        // Insert requested transitions connecting the new state.
        var transitions = CleanTransitions(edit);
        if (transitions.Count > 0)
        {
            var known = states.Select(state => state.Name).Append(edit.Name).ToHashSet(StringComparer.Ordinal);
            var transitionIndent = indent;

            foreach (var transition in transitions)
            {
                var other = transition.Other.Trim();
                if (!known.Contains(other))
                {
                    throw new InvalidOperationException($"State '{other}' was not found.");
                }

                var from = transition.Incoming ? other : edit.Name;
                var to = transition.Incoming ? edit.Name : other;
                var line = BuildTransitionLine(transitionIndent, from, to, transition);

                // Insert before the machine close; re-find it after each insert.
                var insertAt = FindMachineClose(lines, header);
                lines.Insert(insertAt, line);
            }
        }

        var updated = Join(lines, newLine);
        if (edit.MakeInitial || !hadInitial)
        {
            updated = SetInitialState(updated, edit.Name);
        }

        return updated;
    }

    public string UpdateState(string source, string originalName, StateEdit edit)
    {
        Validate(edit);

        var (lines, newLine) = Split(source);
        var header = FindHeader(lines);
        var close = FindMachineClose(lines, header);
        var states = FindStates(lines, header, close);
        var target = states.FirstOrDefault(state =>
            string.Equals(state.Name, originalName, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"State '{originalName}' was not found.");

        var renaming = !string.Equals(originalName, edit.Name, StringComparison.Ordinal);
        if (renaming && states.Any(state => string.Equals(state.Name, edit.Name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"A state named '{edit.Name}' already exists.");
        }

        var indent = IndentOf(lines[target.Start]);
        var replacement = BuildStateLines(indent, edit);
        lines.RemoveRange(target.Start, target.End - target.Start + 1);
        lines.InsertRange(target.Start, replacement);

        if (renaming)
        {
            RenameReferences(lines, originalName, edit.Name);
        }

        if (edit.ReplaceTransitions)
        {
            // Replace this state's submitted connections while preserving
            // every unrelated transition in the machine.
            var knownStates = states
                .Select(state => string.Equals(state.Name, originalName, StringComparison.Ordinal)
                    ? edit.Name
                    : state.Name)
                .ToHashSet(StringComparer.Ordinal);
            close = FindMachineClose(lines, header);
            for (var index = close - 1; index > header; index--)
            {
                var match = TransitionRegex.Match(lines[index]);
                if (match.Success &&
                    (string.Equals(match.Groups[1].Value, edit.Name, StringComparison.Ordinal) ||
                     string.Equals(match.Groups[2].Value, edit.Name, StringComparison.Ordinal)))
                {
                    lines.RemoveAt(index);
                }
            }

            foreach (var transition in CleanTransitions(edit))
            {
                var other = transition.Other.Trim();
                if (!knownStates.Contains(other))
                {
                    throw new InvalidOperationException($"State '{other}' was not found.");
                }

                var from = transition.Incoming ? other : edit.Name;
                var to = transition.Incoming ? edit.Name : other;
                var line = BuildTransitionLine(indent, from, to, transition);
                lines.Insert(FindMachineClose(lines, header), line);
            }
        }

        var updated = Join(lines, newLine);
        if (edit.MakeInitial)
        {
            updated = SetInitialState(updated, edit.Name);
        }

        return updated;
    }

    public string DeleteState(string source, string name)
    {
        ValidateName(name);

        var (lines, newLine) = Split(source);
        var header = FindHeader(lines);
        var close = FindMachineClose(lines, header);
        var states = FindStates(lines, header, close);
        var target = states.FirstOrDefault(state =>
            string.Equals(state.Name, name, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"State '{name}' was not found.");

        if (states.Count <= 1)
        {
            throw new InvalidOperationException("A machine needs at least one state.");
        }

        var wasInitial = string.Equals(FindInitialName(lines, header, close), name, StringComparison.Ordinal);

        lines.RemoveRange(target.Start, target.End - target.Start + 1);

        close = FindMachineClose(lines, header);
        for (var index = close - 1; index > header; index--)
        {
            var transition = TransitionRegex.Match(lines[index]);
            if (!transition.Success)
            {
                continue;
            }

            if (string.Equals(transition.Groups[1].Value, name, StringComparison.Ordinal) ||
                string.Equals(transition.Groups[2].Value, name, StringComparison.Ordinal))
            {
                lines.RemoveAt(index);
            }
        }

        var remaining = FindStates(lines, header, FindMachineClose(lines, header));
        if (remaining.Count == 0)
        {
            throw new InvalidOperationException("A machine needs at least one state.");
        }

        var updated = Join(lines, newLine);
        if (wasInitial)
        {
            updated = SetInitialState(updated, remaining[0].Name);
        }

        return updated;
    }

    public string SetInitialState(string source, string name)
    {
        ValidateName(name);

        var (lines, newLine) = Split(source);
        var header = FindHeader(lines);
        var close = FindMachineClose(lines, header);
        var states = FindStates(lines, header, close);

        if (!states.Any(state => string.Equals(state.Name, name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"State '{name}' was not found.");
        }

        for (var index = header + 1; index < close; index++)
        {
            if (!InitialRegex.IsMatch(lines[index]))
            {
                continue;
            }

            lines[index] = $"{IndentOf(lines[index])}[*] --> {name}";
            return Join(lines, newLine);
        }

        var indent = states.Count > 0 ? IndentOf(lines[states[0].Start]) : GuessIndent(lines, header);
        lines.Insert(header + 1, $"{indent}[*] --> {name}");
        return Join(lines, newLine);
    }

    private static void RenameReferences(List<string> lines, string oldName, string newName)
    {
        var fromPattern = new Regex(
            $@"^(\s*){Regex.Escape(oldName)}(\s*-->\s*)",
            RegexOptions.Compiled);
        var toPattern = new Regex(
            $@"^(\s*[A-Za-z_][A-Za-z0-9_]*\s*-->\s*){Regex.Escape(oldName)}(?=\s|:|$)",
            RegexOptions.Compiled);

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];

            var initial = InitialRegex.Match(line);
            if (initial.Success && string.Equals(initial.Groups[1].Value, oldName, StringComparison.Ordinal))
            {
                lines[index] = $"{IndentOf(line)}[*] --> {newName}";
                continue;
            }

            if (fromPattern.IsMatch(line))
            {
                line = fromPattern.Replace(line, match => match.Groups[1].Value + newName + match.Groups[2].Value);
            }

            if (toPattern.IsMatch(line))
            {
                line = toPattern.Replace(line, match => match.Groups[1].Value + newName);
            }

            lines[index] = line;
        }
    }

    private static List<string> BuildStateLines(string indent, StateEdit edit)
    {
        var header = $"state {edit.Name}";
        var description = CleanDescription(edit.Description);
        if (description is not null)
        {
            header += $": \"{description}\"";
        }

        var entryActions = CleanActions(edit.EntryActions);
        var exitActions = CleanActions(edit.ExitActions);

        if (entryActions.Count == 0 && exitActions.Count == 0)
        {
            return new List<string> { indent + header };
        }

        var lines = new List<string> { indent + header + " {" };
        foreach (var action in entryActions)
        {
            lines.Add($"{indent}  entry / {action}");
        }

        foreach (var action in exitActions)
        {
            lines.Add($"{indent}  exit / {action}");
        }

        lines.Add(indent + "}");
        return lines;
    }

    private static List<string> CleanActions(IReadOnlyList<string> actions) =>
        actions
            .Where(action => !string.IsNullOrWhiteSpace(action))
            .Select(action => action.Trim())
            .ToList();

    private static List<StateTransitionEdit> CleanTransitions(StateEdit edit) =>
        edit.Transitions
            .Where(transition => !string.IsNullOrWhiteSpace(transition.Other))
            .Where(transition => !string.Equals(transition.Other.Trim(), edit.Name, StringComparison.Ordinal))
            .ToList();

    private static string BuildTransitionLine(string indent, string from, string to, StateTransitionEdit transition)
    {
        var line = $"{indent}{from} --> {to}";

        var ev = string.IsNullOrWhiteSpace(transition.Event) ? null : transition.Event.Trim();
        var guard = string.IsNullOrWhiteSpace(transition.Guard) ? null : transition.Guard.Trim();
        var action = string.IsNullOrWhiteSpace(transition.Action) ? null : transition.Action.Trim();

        if (ev is not null || guard is not null || action is not null)
        {
            line += " : " + (ev ?? string.Empty);
            if (guard is not null)
            {
                line += $" [{guard}]";
            }

            if (action is not null)
            {
                line += $" / {action}";
            }
        }

        return line;
    }

    private static string? CleanDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        // The DSL parser accepts simple quoted text, not escaped quotes.
        return description.Trim().Replace('"', '\'');
    }

    private static List<StateSpan> FindStates(List<string> lines, int header, int close)
    {
        var states = new List<StateSpan>();
        for (var index = header + 1; index < close; index++)
        {
            var match = StateRegex.Match(lines[index]);
            if (!match.Success)
            {
                continue;
            }

            var end = index;
            if (match.Groups[4].Success)
            {
                for (var inner = index + 1; inner < close; inner++)
                {
                    if (lines[inner].Trim() == "}")
                    {
                        end = inner;
                        break;
                    }
                }
            }

            states.Add(new StateSpan(match.Groups[1].Value, index, end));
            index = end;
        }

        return states;
    }

    private static string? FindInitialName(List<string> lines, int header, int close)
    {
        for (var index = header + 1; index < close; index++)
        {
            var match = InitialRegex.Match(lines[index]);
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }

        return null;
    }

    private static int FindHeader(List<string> lines)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (HeaderRegex.IsMatch(lines[index]))
            {
                return index;
            }
        }

        throw new InvalidOperationException("The machine header could not be found.");
    }

    private static int FindMachineClose(List<string> lines, int header)
    {
        var inState = false;
        for (var index = header + 1; index < lines.Count; index++)
        {
            var trimmed = lines[index].Trim();
            if (inState)
            {
                if (trimmed == "}")
                {
                    inState = false;
                }

                continue;
            }

            var state = StateRegex.Match(lines[index]);
            if (state.Success)
            {
                if (state.Groups[4].Success)
                {
                    inState = true;
                }

                continue;
            }

            if (trimmed == "}")
            {
                return index;
            }
        }

        throw new InvalidOperationException("The machine is missing its closing brace.");
    }

    private static string GuessIndent(List<string> lines, int header) =>
        header + 1 < lines.Count && lines[header + 1].Trim().Length > 0
            ? IndentOf(lines[header + 1])
            : "  ";

    private static string IndentOf(string line) => line[..(line.Length - line.TrimStart().Length)];

    private static void Validate(StateEdit edit)
    {
        ValidateName(edit.Name);

        if (edit.Description is not null &&
            (edit.Description.Contains('\n') || edit.Description.Contains('\r')))
        {
            throw new InvalidOperationException("Descriptions must be single-line text.");
        }

        foreach (var action in edit.EntryActions.Concat(edit.ExitActions))
        {
            if (action.Contains('\n') || action.Contains('\r'))
            {
                throw new InvalidOperationException("Actions must be single-line text.");
            }
        }

        foreach (var transition in edit.Transitions.Where(transition => !string.IsNullOrWhiteSpace(transition.Other)))
        {
            var other = transition.Other.Trim();
            if (!NameRegex.IsMatch(other))
            {
                throw new InvalidOperationException(
                    "State names must start with a letter or underscore and contain only letters, digits, and underscores.");
            }

            if (string.Equals(other, edit.Name, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("A connection must target a different state.");
            }

            foreach (var text in new[] { transition.Event, transition.Guard, transition.Action })
            {
                if (text is not null && (text.Contains('\n') || text.Contains('\r')))
                {
                    throw new InvalidOperationException("Transition fields must be single-line text.");
                }
            }
        }
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !NameRegex.IsMatch(name))
        {
            throw new InvalidOperationException(
                "State names must start with a letter or underscore and contain only letters, digits, and underscores.");
        }
    }

    private static (List<string> Lines, string NewLine) Split(string source)
    {
        var newLine = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var normalized = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return (normalized.Split('\n').ToList(), newLine);
    }

    private static string Join(List<string> lines, string newLine) => string.Join(newLine, lines);

    private sealed record StateSpan(string Name, int Start, int End);
}
