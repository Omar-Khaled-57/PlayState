using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using PlayState.App.Infrastructure;
using PlayState.Core.Models;
using PlayState.Core.Simulation;

namespace PlayState.App.ViewModels;

public sealed record SimulatorEventSuggestion(string EventName, bool IsPossible, string FlowDescription)
{
    public string StatusText => IsPossible ? "Possible" : "Impossible";
}

public sealed class SimulatorViewModel : ViewModelBase
{
    private readonly DispatcherTimer _runTimer;
    private readonly DispatcherTimer _autoTimer;
    private readonly List<string> _availableEvents = new();
    private FsmSimulator? _simulator;
    private string _eventText = string.Empty;
    private string _autoEvents = string.Empty;
    private string _currentState = "—";
    private string? _selectedState;
    private int _speedMs = 600;
    private int _periodMs = 1500;
    private int _stepCount;
    private int _queuedCount;
    private bool _isRunning;
    private string _runButtonLabel = "Run";
    private string _runStatus = "Run follows outgoing events. Post a custom event or use Step.";
    private SimulationLogEntry? _lastTransition;
    private bool _isAuto;
    private int _autoIndex;
    private bool _isEventSuggestionsOpen;
    private bool _isCycleEventSuggestionsOpen;

    public SimulatorViewModel()
    {
        PostCommand = new RelayCommand(_ => Post(), _ => _simulator is not null && !string.IsNullOrWhiteSpace(EventText));
        StepCommand = new RelayCommand(_ => Step(), _ => _simulator is not null);
        ResetCommand = new RelayCommand(_ => Reset(), _ => _simulator is not null);
        ClearLogCommand = new RelayCommand(_ => ClearLog(), _ => _simulator is not null);
        ToggleRunCommand = new RelayCommand(_ => ToggleRun(), _ => _simulator is not null);

        _runTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_speedMs) };
        _runTimer.Tick += (_, _) => RunStep();

        _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_periodMs) };
        _autoTimer.Tick += (_, _) => PostNextAutoEvent();
    }

    public ObservableCollection<SimulationLogEntry> Log { get; } = new();

    /// <summary>The declared states of the active machine, used by the jump selector.</summary>
    public ObservableCollection<string> StateNames { get; } = new();

    public ObservableCollection<SimulatorEventSuggestion> EventSuggestions { get; } = new();

    public ObservableCollection<SimulatorEventSuggestion> CycleEventSuggestions { get; } = new();

    public bool IsEventSuggestionsOpen
    {
        get => _isEventSuggestionsOpen;
        set => SetProperty(ref _isEventSuggestionsOpen, value);
    }

    public bool IsCycleEventSuggestionsOpen
    {
        get => _isCycleEventSuggestionsOpen;
        set => SetProperty(ref _isCycleEventSuggestionsOpen, value);
    }

    /// <summary>
    /// Moves the live session when the user chooses a state from the jump
    /// selector. Setting the value from <see cref="Refresh"/> is a no-op because
    /// it already matches <see cref="CurrentState"/>.
    /// </summary>
    public string? SelectedState
    {
        get => _selectedState;
        set
        {
            if (!SetProperty(ref _selectedState, value) || string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (!string.Equals(value, CurrentState, StringComparison.Ordinal))
            {
                SetCurrentState(value);
            }
        }
    }

    public string EventText
    {
        get => _eventText;
        set
        {
            value ??= string.Empty;
            if (SetProperty(ref _eventText, value))
            {
                (PostCommand as RelayCommand)?.RaiseCanExecuteChanged();
                RefreshEventSuggestions();
                IsEventSuggestionsOpen = !string.IsNullOrWhiteSpace(value) && EventSuggestions.Count > 0;
            }
        }
    }

    public string AutoEvents
    {
        get => _autoEvents;
        set
        {
            value ??= string.Empty;
            if (!SetProperty(ref _autoEvents, value))
            {
                return;
            }

            RefreshCycleEventSuggestions();
            IsCycleEventSuggestionsOpen =
                !string.IsNullOrWhiteSpace(CurrentCycleEventQuery) &&
                CycleEventSuggestions.Count > 0;

            if (!IsAuto)
            {
                return;
            }

            _autoTimer.Stop();
            _autoIndex = 0;
            if (string.IsNullOrWhiteSpace(value))
            {
                _isAuto = false;
                OnPropertyChanged(nameof(IsAuto));
                RunStatus = "Enter comma-separated events to use Auto.";
                return;
            }

            _autoTimer.Start();
            PostNextAutoEvent();
        }
    }

    public string CurrentState
    {
        get => _currentState;
        private set => SetProperty(ref _currentState, value);
    }

    public int SpeedMs
    {
        get => _speedMs;
        set
        {
            if (SetProperty(ref _speedMs, value))
            {
                _runTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, value));
            }
        }
    }

    public int PeriodMs
    {
        get => _periodMs;
        set
        {
            if (SetProperty(ref _periodMs, value))
            {
                _autoTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(100, value));
            }
        }
    }

    public int StepCount
    {
        get => _stepCount;
        private set => SetProperty(ref _stepCount, value);
    }

    public int QueuedCount
    {
        get => _queuedCount;
        private set => SetProperty(ref _queuedCount, value);
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                RunButtonLabel = value ? "Pause" : "Run";
            }
        }
    }

    public string RunButtonLabel
    {
        get => _runButtonLabel;
        private set => SetProperty(ref _runButtonLabel, value);
    }

    public string RunStatus
    {
        get => _runStatus;
        private set => SetProperty(ref _runStatus, value);
    }

    public SimulationLogEntry? LastTransition
    {
        get => _lastTransition;
        private set => SetProperty(ref _lastTransition, value);
    }

    public bool IsAuto
    {
        get => _isAuto;
        set
        {
            if (SetProperty(ref _isAuto, value))
            {
                if (value)
                {
                    if (_simulator is null)
                    {
                        RunStatus = "No machine loaded. Auto events are off.";
                        // Keep the checkbox unchecked without re-entering the setter.
                        _isAuto = false;
                        OnPropertyChanged(nameof(IsAuto));
                        return;
                    }

                    _autoIndex = 0;
                    _autoTimer.Start();
                    PostNextAutoEvent();
                }
                else
                {
                    _autoTimer.Stop();
                }
            }
        }
    }

    public ICommand PostCommand { get; }
    public ICommand StepCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand ClearLogCommand { get; }
    public ICommand ToggleRunCommand { get; }

    public void ShowAllEventSuggestions()
    {
        RefreshEventSuggestions();

        IsEventSuggestionsOpen = EventSuggestions.Count > 0;
    }

    public void CloseEventSuggestions() => IsEventSuggestionsOpen = false;

    public void ShowAllCycleEventSuggestions()
    {
        RefreshCycleEventSuggestions();

        IsCycleEventSuggestionsOpen = CycleEventSuggestions.Count > 0;
    }

    public void CloseCycleEventSuggestions() => IsCycleEventSuggestionsOpen = false;

    public void SelectEventSuggestion(string eventName)
    {
        EventText = eventName;
        IsEventSuggestionsOpen = false;
    }

    public void SelectCycleEventSuggestion(string eventName)
    {
        var separatorIndex = AutoEvents.LastIndexOf(',');
        var prefix = separatorIndex >= 0
            ? AutoEvents[..(separatorIndex + 1)].TrimEnd()
            : string.Empty;
        AutoEvents = prefix.Length == 0
            ? $"{eventName}, "
            : $"{prefix} {eventName}, ";
        IsCycleEventSuggestionsOpen = false;
    }

    public void ReportStatus(string status) => RunStatus = status;

    public void SetSimulator(FsmSimulator? simulator)
    {
        StopTimers();
        _simulator = simulator;
        SetAvailableEvents(simulator?.Definition);
        LastTransition = null;
        _autoIndex = 0;
        Refresh();
        RunStatus = simulator is null
            ? "Select a valid machine before simulating."
            : "Run follows outgoing events. Post a custom event or use Step.";
        RaiseCommands();
    }

    /// <summary>
    /// Updates the live definition after a DSL edit. Unlike SetSimulator this
    /// preserves timers, current state, queue, steps and log.
    /// </summary>
    public void ApplyDefinition(FsmDefinition definition)
    {
        if (_simulator is null)
        {
            SetSimulator(new FsmSimulator(definition));
            return;
        }

        _simulator.UpdateDefinition(definition);
        SetAvailableEvents(definition);
        Refresh();
    }

    /// <summary>
    /// Moves the live session to a state chosen from the graph. Queued events
    /// are cleared so the jump is a clean inspection point.
    /// </summary>
    public void SetCurrentState(string stateName)
    {
        if (_simulator is null)
        {
            return;
        }

        try
        {
            _simulator.SetCurrentState(stateName);
        }
        catch (ArgumentException exception)
        {
            RunStatus = exception.Message;
            return;
        }

        LastTransition = null;
        Refresh();
        RunStatus = $"Jumped to '{stateName}'.";
    }

    private void Post()
    {
        if (_simulator is null || string.IsNullOrWhiteSpace(EventText))
        {
            return;
        }

        _simulator.Post(EventText);
        EventText = string.Empty;
        Refresh();
        RunStatus = QueuedCount == 1 ? "Event queued. Ready to run." : $"{QueuedCount} events queued. Ready to run.";
    }

    private void Step()
    {
        if (_simulator is null)
        {
            return;
        }

        var result = _simulator.Step();
        LastTransition = result.Kind == SimulationLogKind.Transition ? result : null;
        Refresh();
        RunStatus = _simulator.CanStep
            ? IsRunning ? "Running." : "Ready to process the next event."
            : IsAuto ? "Waiting for the next auto event." : "Queue empty. Post an event to continue.";
    }

    private void Reset()
    {
        _simulator?.Reset();
        _autoIndex = 0;
        LastTransition = null;
        Refresh();
        RunStatus = "Reset. Run follows outgoing events from the initial state.";
    }

    private void ClearLog()
    {
        _simulator?.ClearLog();
        LastTransition = null;
        Refresh();
    }

    private void ToggleRun()
    {
        if (IsRunning)
        {
            _runTimer.Stop();
            IsRunning = false;
            RunStatus = "Paused.";
        }
        else
        {
            if (_simulator is null)
            {
                RunStatus = "Select a valid machine before running.";
                return;
            }

            IsRunning = true;
            RunStatus = "Running.";
            _runTimer.Start();
        }
    }

    private void RunStep()
    {
        if (_simulator is null)
        {
            _runTimer.Stop();
            IsRunning = false;
            RunStatus = "Select a valid machine before running.";
            return;
        }

        if (_simulator.IsTerminal)
        {
            StopAtTerminal();
            return;
        }

        if (!_simulator.CanStep)
        {
            var nextEvent = _simulator.NextEventForCurrentState;
            if (nextEvent is null)
            {
                StopAtTerminal();
                return;
            }

            if (IsAuto)
            {
                RunStatus = "Waiting for the next auto event.";
                return;
            }

            _simulator.Post(nextEvent);
            Refresh();
            RunStatus = $"Running - posted {nextEvent}.";
        }

        Step();
        if (_simulator is not null)
        {
            if (_simulator.IsTerminal)
            {
                StopAtTerminal();
            }
            else if (!_simulator.CanStep)
            {
                RunStatus = IsAuto
                    ? "Waiting for the next auto event."
                    : $"Running - next event: {_simulator.NextEventForCurrentState}.";
            }
        }
    }

    /// <summary>
    /// Stops both playback timers at a state with no outgoing transition. Auto
    /// mode must stop too, otherwise it keeps queueing events that can never
    /// advance the machine.
    /// </summary>
    private void StopAtTerminal()
    {
        _runTimer.Stop();
        _autoTimer.Stop();
        IsRunning = false;
        if (IsAuto)
        {
            _isAuto = false;
            OnPropertyChanged(nameof(IsAuto));
        }

        RunStatus = $"No outgoing transition from {_simulator?.CurrentState}.";
    }

    /// <summary>
    /// Stops every dispatch timer before this view model is discarded, such as
    /// during a local-data reset. DispatcherTimer roots itself, so leaving a
    /// timer running would keep the old simulator stepping invisibly.
    /// </summary>
    public void Shutdown() => StopTimers();

    private void StopTimers()
    {
        _runTimer.Stop();
        _autoTimer.Stop();
        IsRunning = false;
        IsAuto = false;
    }

    private void SetAvailableEvents(FsmDefinition? definition)
    {
        var wereEventSuggestionsOpen = IsEventSuggestionsOpen;
        var wereCycleSuggestionsOpen = IsCycleEventSuggestionsOpen;
        _availableEvents.Clear();
        if (definition is not null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var eventName in definition.Transitions
                         .Select(transition => transition.Event)
                         .Where(eventName => !string.IsNullOrWhiteSpace(eventName))
                         .Select(eventName => eventName!.Trim()))
            {
                if (seen.Add(eventName))
                {
                    _availableEvents.Add(eventName);
                }
            }
        }

        RefreshEventSuggestions();
        IsEventSuggestionsOpen = wereEventSuggestionsOpen && EventSuggestions.Count > 0;
        RefreshCycleEventSuggestions();
        IsCycleEventSuggestionsOpen = wereCycleSuggestionsOpen && CycleEventSuggestions.Count > 0;
    }

    private void RefreshEventSuggestions()
    {
        var query = EventText.Trim();
        var state = _simulator?.CurrentState;
        EventSuggestions.Clear();
        foreach (var eventName in _availableEvents)
        {
            if (query.Length == 0 || eventName.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                EventSuggestions.Add(CreateEventSuggestion(eventName, state));
            }
        }
    }

    private string CurrentCycleEventQuery
    {
        get
        {
            var separatorIndex = AutoEvents.LastIndexOf(',');
            return (separatorIndex >= 0 ? AutoEvents[(separatorIndex + 1)..] : AutoEvents).Trim();
        }
    }

    private void RefreshCycleEventSuggestions()
    {
        var query = CurrentCycleEventQuery;
        var state = GetCycleSuggestionState();
        CycleEventSuggestions.Clear();
        foreach (var eventName in _availableEvents)
        {
            if (query.Length == 0 || eventName.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                CycleEventSuggestions.Add(CreateEventSuggestion(eventName, state));
            }
        }
    }

    private SimulatorEventSuggestion CreateEventSuggestion(string eventName, string? state)
    {
        if (state is null)
        {
            return new SimulatorEventSuggestion(eventName, false, "No active simulation state");
        }

        var transition = FindEventTransition(state, eventName);
        return transition is null
            ? new SimulatorEventSuggestion(eventName, false, $"No {eventName} transition from {state}")
            : new SimulatorEventSuggestion(eventName, true, $"{state} → {transition.To}");
    }

    private string? GetCycleSuggestionState()
    {
        if (_simulator is null)
        {
            return null;
        }

        var separatorIndex = AutoEvents.LastIndexOf(',');
        var prefix = separatorIndex >= 0 ? AutoEvents[..separatorIndex] : string.Empty;
        var state = _simulator.CurrentState;
        foreach (var eventName in prefix.Split(
                     ',',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var transition = FindEventTransition(state, eventName);
            if (transition is not null)
            {
                state = transition.To;
                continue;
            }

            var epsilon = _simulator.Definition.Transitions.FirstOrDefault(candidate =>
                candidate.From.Equals(state, StringComparison.Ordinal) &&
                string.IsNullOrWhiteSpace(candidate.Event));
            if (epsilon is not null)
            {
                state = epsilon.To;
            }
        }

        return state;
    }

    private TransitionDefinition? FindEventTransition(string state, string eventName) =>
        _simulator?.Definition.Transitions.FirstOrDefault(candidate =>
            candidate.From.Equals(state, StringComparison.Ordinal) &&
            string.Equals(candidate.Event, eventName, StringComparison.Ordinal));

    private void PostNextAutoEvent()
    {
        if (_simulator is null)
        {
            _autoTimer.Stop();
            if (IsAuto)
            {
                _isAuto = false;
                OnPropertyChanged(nameof(IsAuto));
            }

            return;
        }

        var events = AutoEvents
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToArray();

        if (events.Length == 0)
        {
            _autoTimer.Stop();
            if (IsAuto)
            {
                _isAuto = false;
                OnPropertyChanged(nameof(IsAuto));
            }

            RunStatus = "Enter comma-separated events to use Auto.";
            return;
        }

        if (_simulator.IsTerminal)
        {
            StopAtTerminal();
            return;
        }

        // Auto must not build a backlog while Run is paused: those stale events
        // would all replay when playback resumes. Queued events take priority.
        if (_simulator.QueuedEventCount > 0)
        {
            if (!IsRunning)
            {
                RunStatus = "Auto waiting for queued events to drain.";
            }

            return;
        }

        if (!IsRunning)
        {
            RunStatus = "Auto waiting for Run.";
            return;
        }

        _simulator.Post(events[_autoIndex % events.Length]);
        _autoIndex++;
        Refresh();
        if (!IsRunning)
        {
            RunStatus = "Auto event queued.";
        }
    }

    private void Refresh()
    {
        SyncLog();
        SyncStateNames();

        if (_simulator is not null)
        {
            CurrentState = _simulator.CurrentState;
            StepCount = _simulator.StepCount;
            QueuedCount = _simulator.QueuedEventCount;
        }
        else
        {
            CurrentState = "—";
            StepCount = 0;
            QueuedCount = 0;
        }

        // Keep the jump selector on the live state without re-entering the
        // setter, which would try to move the runtime again.
        if (!string.Equals(_selectedState, CurrentState, StringComparison.Ordinal))
        {
            _selectedState = CurrentState;
            OnPropertyChanged(nameof(SelectedState));
        }

        RefreshEventSuggestions();
        RefreshCycleEventSuggestions();
    }

    private void SyncStateNames()
    {
        var states = _simulator?.Definition.States
            .Select(state => state.Name)
            .ToArray() ?? Array.Empty<string>();

        if (StateNames.SequenceEqual(states, StringComparer.Ordinal))
        {
            return;
        }

        StateNames.Clear();
        foreach (var name in states)
        {
            StateNames.Add(name);
        }
    }

    /// <summary>
    /// Mirrors appended entries instead of rebuilding the collection on every
    /// tick. This keeps the ListBox selection and scroll position stable.
    /// </summary>
    private void SyncLog()
    {
        var source = _simulator?.Log ?? Array.Empty<SimulationLogEntry>();

        if (Log.Count == 0)
        {
            while (Log.Count < source.Count)
            {
                Log.Add(source[Log.Count]);
            }

            return;
        }

        // Entries are immutable and appended at the end, with the oldest
        // dropped once the cap is reached. Aligning on the last entry keeps
        // updates incremental even after that trim.
        var lastMirror = Log[Log.Count - 1];
        var lastIndex = -1;
        for (var index = source.Count - 1; index >= 0; index--)
        {
            if (ReferenceEquals(source[index], lastMirror))
            {
                lastIndex = index;
                break;
            }
        }

        if (lastIndex < 0)
        {
            Log.Clear();
        }
        else
        {
            var expectedCount = lastIndex + 1;
            while (Log.Count > expectedCount)
            {
                Log.RemoveAt(0);
            }
        }

        while (Log.Count < source.Count)
        {
            Log.Add(source[Log.Count]);
        }

        while (Log.Count > source.Count)
        {
            Log.RemoveAt(Log.Count - 1);
        }
    }

    private void RaiseCommands()
    {
        (PostCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (StepCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (ResetCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (ClearLogCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (ToggleRunCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }
}
