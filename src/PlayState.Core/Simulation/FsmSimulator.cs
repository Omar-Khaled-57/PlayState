using PlayState.Core.Models;

namespace PlayState.Core.Simulation;

/// <summary>
/// Deterministic FSM runtime. Guards and actions are recorded but not
/// executed in v1 — the simulator models state flow, it does not run user
/// code.
/// </summary>
public sealed class FsmSimulator
{
    private const int MaxLogEntries = 500;

    private FsmDefinition _definition;
    private readonly Queue<string> _queue = new();
    private readonly List<SimulationLogEntry> _log = new();

    public FsmSimulator(FsmDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.InitialState))
        {
            throw new ArgumentException("A simulator requires an initial state.", nameof(definition));
        }

        _definition = definition;
        CurrentState = definition.InitialState;
        Add(SimulationLogKind.Info, $"Initialised at '{CurrentState}'.");
        LogStateActions(CurrentState, "Entry", CurrentState, CurrentState, eventName: null);
    }

    /// <summary>
    /// Rebinds the runtime to a newly parsed definition while keeping the
    /// current state, queue, steps and log. This lets the DSL be edited without
    /// throwing away an active simulation session.
    /// </summary>
    public void UpdateDefinition(FsmDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.InitialState))
        {
            throw new ArgumentException("A simulator requires an initial state.", nameof(definition));
        }

        _definition = definition;

        var knownStates = definition.States
            .Select(state => state.Name)
            .Concat(definition.Transitions.SelectMany(transition => new[] { transition.From, transition.To }))
            .Distinct(StringComparer.Ordinal);

        if (!knownStates.Contains(CurrentState, StringComparer.Ordinal))
        {
            CurrentState = definition.InitialState!;
            Add(SimulationLogKind.Info, $"Current state no longer exists; moved to '{CurrentState}'.");
            LogStateActions(CurrentState, "Entry", CurrentState, CurrentState, eventName: null);
        }
    }

    public string CurrentState { get; private set; }

    /// <summary>The definition currently bound to the runtime.</summary>
    public FsmDefinition Definition => _definition;

    public IReadOnlyList<SimulationLogEntry> Log => _log;

    public int QueuedEventCount => _queue.Count;

    /// <summary>Whether one call to Step can process a queued event or epsilon transition.</summary>
    public bool CanStep => _queue.Count > 0 || FindEpsilonTransition() is not null;

    /// <summary>The first declared event leaving the active state, for continuous graph playback.</summary>
    public string? NextEventForCurrentState => _definition.Transitions
        .FirstOrDefault(candidate =>
            candidate.From.Equals(CurrentState, StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(candidate.Event))?.Event;

    /// <summary>True when the active state has no outgoing transition, eventful or eventless.</summary>
    public bool IsTerminal => !_definition.Transitions.Any(candidate =>
        candidate.From.Equals(CurrentState, StringComparison.Ordinal));

    public int StepCount { get; private set; }

    public void Reset()
    {
        _queue.Clear();
        CurrentState = _definition.InitialState!;
        StepCount = 0;
        _log.Clear();
        Add(SimulationLogKind.Info, $"Reset to '{CurrentState}'.");
        LogStateActions(CurrentState, "Entry", CurrentState, CurrentState, eventName: null);
    }

    public void ClearLog() => _log.Clear();

    /// <summary>
    /// Moves the runtime to an arbitrary declared state. This powers the
    /// graph's "Set as current state" action, so an in-progress simulation can
    /// be inspected from any point without hand-crafting the event path.
    /// </summary>
    public void SetCurrentState(string stateName)
    {
        if (string.IsNullOrWhiteSpace(stateName))
        {
            throw new ArgumentException("A state name is required.", nameof(stateName));
        }

        var name = stateName.Trim();
        if (!_definition.States.Any(state => state.Name.Equals(name, StringComparison.Ordinal)))
        {
            throw new ArgumentException($"State '{name}' is not part of the machine.", nameof(stateName));
        }

        var previous = CurrentState;
        _queue.Clear();
        CurrentState = name;
        Add(SimulationLogKind.Info, $"Moved from '{previous}' to '{CurrentState}'.", fromState: previous, toState: CurrentState);
        LogStateActions(CurrentState, "Entry", previous, CurrentState, eventName: null);
    }

    public void Post(string eventName)
    {
        if (string.IsNullOrWhiteSpace(eventName))
        {
            throw new ArgumentException("An event name is required.", nameof(eventName));
        }

        var name = eventName.Trim();
        _queue.Enqueue(name);
        Add(SimulationLogKind.Info, $"Queued event '{name}'.", eventName: name);
    }

    public SimulationLogEntry Step()
    {
        if (_queue.Count == 0)
        {
            var epsilon = FindEpsilonTransition();
            return epsilon is null
                ? Add(SimulationLogKind.Info, "No queued event to step.")
                : ApplyTransition(epsilon, "ε", eventName: null);
        }

        var eventName = _queue.Dequeue();
        var transition = _definition.Transitions.FirstOrDefault(candidate =>
            candidate.From.Equals(CurrentState, StringComparison.Ordinal) &&
            string.Equals(candidate.Event, eventName, StringComparison.Ordinal));

        if (transition is null)
        {
            var epsilon = FindEpsilonTransition();
            if (epsilon is null)
            {
                return Add(
                    SimulationLogKind.Ignored,
                    $"Ignored '{eventName}' in '{CurrentState}' — no matching transition.",
                    fromState: CurrentState,
                    eventName: eventName);
            }

            Add(
                SimulationLogKind.Ignored,
                $"Ignored '{eventName}' in '{CurrentState}' — no matching transition; following ε.",
                fromState: CurrentState,
                eventName: eventName);
            return ApplyTransition(epsilon, "ε", eventName: null);
        }

        return ApplyTransition(transition, eventName, eventName);
    }

    private TransitionDefinition? FindEpsilonTransition() =>
        _definition.Transitions.FirstOrDefault(candidate =>
            candidate.From.Equals(CurrentState, StringComparison.Ordinal) &&
            string.IsNullOrWhiteSpace(candidate.Event));

    private SimulationLogEntry ApplyTransition(TransitionDefinition transition, string label, string? eventName)
    {
        if (transition.Guard is not null)
        {
            Add(
                SimulationLogKind.Guard,
                $"Guard [{transition.Guard}] recorded but not evaluated in v1.",
                fromState: CurrentState,
                toState: transition.To,
                eventName: eventName);
        }

        var fromState = CurrentState;
        LogStateActions(fromState, "Exit", fromState, transition.To, eventName);

        CurrentState = transition.To;
        StepCount++;

        if (transition.Action is not null)
        {
            Add(
                SimulationLogKind.Action,
                $"Action: {transition.Action}",
                fromState: fromState,
                toState: CurrentState,
                eventName: eventName);
        }

        LogStateActions(CurrentState, "Entry", fromState, CurrentState, eventName);

        return Add(
            SimulationLogKind.Transition,
            $"{fromState} --{label}--> {CurrentState}",
            fromState: fromState,
            toState: CurrentState,
            eventName: eventName,
            guard: transition.Guard,
            action: transition.Action);
    }

    private void LogStateActions(
        string state,
        string prefix,
        string fromState,
        string toState,
        string? eventName)
    {
        var definition = _definition.States.FirstOrDefault(candidate =>
            candidate.Name.Equals(state, StringComparison.Ordinal));
        if (definition is null)
        {
            return;
        }

        var actions = prefix.Equals("Entry", StringComparison.Ordinal)
            ? definition.EntryActions
            : definition.ExitActions;

        foreach (var action in actions)
        {
            Add(
                SimulationLogKind.Action,
                $"{prefix}: {action}",
                fromState: fromState,
                toState: toState,
                eventName: eventName);
        }
    }

    private SimulationLogEntry Add(
        SimulationLogKind kind,
        string message,
        string? fromState = null,
        string? toState = null,
        string? eventName = null,
        string? guard = null,
        string? action = null)
    {
        var entry = new SimulationLogEntry
        {
            Kind = kind,
            Message = message,
            FromState = fromState,
            ToState = toState,
            EventName = eventName,
            Guard = guard,
            Action = action
        };

        if (_log.Count >= MaxLogEntries)
        {
            _log.RemoveAt(0);
        }

        _log.Add(entry);
        return entry;
    }
}
