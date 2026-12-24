using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using PlayState.App.Infrastructure;
using PlayState.Core.Editing;
using PlayState.Core.Examples;
using PlayState.Core.Models;
using PlayState.Core.Parsing;
using PlayState.Core.Security;
using PlayState.Core.Simulation;
using PlayState.Core.Storage;

namespace PlayState.App.ViewModels;

public sealed class WorkspaceViewModel : ViewModelBase
{
    private static readonly (string Id, string Label)[] ThemeChoices =
    [
        ("SaltPepper", "Salt & Pepper"),
        ("Light", "Salt & Pepper Light"),
        ("Dark", "Classic navy")
    ];

    // Shared with GraphView so manual positions can be transposed between
    // top-to-bottom and left-to-right without losing their drag offset.
    internal const double GraphOriginX = 70;
    internal const double GraphOriginY = 70;

    private const string StarterMachine = """
        fsm TrafficLight {
          [*] --> Red

          state Red: "Stop signal" {
            entry / turn_on_red()
            exit / turn_off_red()
          }
          state Yellow
          state Green

          Red --> Green : timer_expired
          Green --> Yellow : timer_expired
          Yellow --> Red : timer_expired
        }
        """;

    private readonly LocalAuthService _auth;
    private readonly FsmParser _parser = new();
    private readonly FsmSourceEditor _sourceEditor = new();
    private readonly WorkspaceState _state;
    private readonly DispatcherTimer _saveTimer;
    private bool _isLoading;
    private bool _pendingCloseSave;
    private bool _preserveBackupOnSave;
    private bool _skipInitialSave;
    private bool _isSavedCycleMode;
    private FsmDocument? _selectedMachine;
    private string _username = string.Empty;
    private string? _selectedSavedEventCycleName;
    private string _source = string.Empty;
    private FsmDefinition? _definition;
    private bool _topToBottom = true;
    private string _theme = "SaltPepper";
    private double _zoom = 1.0;
    private string _loadWarning = string.Empty;
    private string _saveWarning = string.Empty;
    private int _stateColorsVersion;
    private int _statePositionsVersion;

    public WorkspaceViewModel(LocalAuthService auth, string username)
    {
        _auth = auth;
        Username = username;

        JsonFileStore.TryRead<WorkspaceState>(
            StoragePaths.WorkspaceFile,
            out var savedState,
            out var loadWarning,
            state => state is WorkspaceState workspace && workspace.IsSupported);

        _state = savedState ?? new WorkspaceState();
        _state.Normalize();
        _preserveBackupOnSave = savedState is not null && loadWarning is not null;

        LoadWarning = loadWarning is null
            ? string.Empty
            : savedState is not null
                ? $"Workspace recovery: {loadWarning} PlayState restored the most recent usable data."
                : $"Workspace recovery: {loadWarning} PlayState created a starter workspace and left the unreadable files untouched.";
        _skipInitialSave = savedState is null && loadWarning is not null;

        if (_state.Machines.Count == 0)
        {
            _state.Machines.Add(new FsmDocument { Name = "TrafficLight", Source = StarterMachine });
        }

        _state.SeedBuiltInExamplesOnce();

        // The UI and the persisted document share one collection. Adding,
        // deleting or importing a machine must mutate what SaveWorkspace writes.
        Machines = _state.Machines;

        _theme = NormalizeTheme(_state.Settings.Theme);
        _topToBottom = !string.Equals(_state.Settings.LayoutDirection, "LR", StringComparison.OrdinalIgnoreCase);
        _zoom = double.IsFinite(_state.Settings.Zoom)
            ? Math.Clamp(_state.Settings.Zoom, 0.5, 2.5)
            : 1.0;

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveWorkspace();
        };

        NewMachineCommand = new RelayCommand(_ => NewMachine());
        DeleteMachineCommand = new RelayCommand(_ => DeleteMachine(), _ => SelectedMachine is not null);
        ImportCommand = new RelayCommand(_ => Import());
        ExportDslCommand = new RelayCommand(_ => ExportDsl(), _ => SelectedMachine is not null);
        ExportJsonCommand = new RelayCommand(_ => ExportJson(), _ => SelectedMachine is not null);
        ToggleLayoutCommand = new RelayCommand(_ => ToggleLayout());
        AutoLayoutCommand = new RelayCommand(_ => AutoLayout(), _ => SelectedMachine is not null);
        ToggleCycleModeCommand = new RelayCommand(_ => ToggleCycleMode());
        LogoutCommand = new RelayCommand(_ => RequestedLogout?.Invoke(this, EventArgs.Empty));
        ResetLocalDataCommand = new RelayCommand(_ => ResetLocalData());
        Simulator.PropertyChanged += Simulator_OnPropertyChanged;

        var active = _state.Machines.FirstOrDefault(machine => machine.Id == _state.ActiveMachineId)
                     ?? _state.Machines.First();
        _isLoading = true;
        SelectedMachine = active;
        Source = active.Source;
        _isLoading = false;
        Parse(resetSimulator: true);
        if (!_skipInitialSave)
        {
            SaveWorkspace();
        }
    }

    public event EventHandler? RequestedLogout;
    public event EventHandler? LocalDataReset;

    public string Username
    {
        get => _username;
        private set => SetProperty(ref _username, value);
    }

    /// <summary>Combined title-bar badge text for accessibility tools.</summary>
    public string LocalBadgeText => $"LOCAL · {Username}";

    /// <summary>Updates the display name (e.g. after a profile edit) and refreshes derived labels.</summary>
    public void SetUsername(string username)
    {
        Username = string.IsNullOrWhiteSpace(username) ? "Player" : username;
        OnPropertyChanged(nameof(LocalBadgeText));
    }

    public string LoadWarning
    {
        get => _loadWarning;
        private set
        {
            if (SetProperty(ref _loadWarning, value))
            {
                OnPropertyChanged(nameof(HasLoadWarning));
            }
        }
    }

    public bool HasLoadWarning => !string.IsNullOrWhiteSpace(LoadWarning);

    public string SaveWarning
    {
        get => _saveWarning;
        private set
        {
            if (SetProperty(ref _saveWarning, value))
            {
                OnPropertyChanged(nameof(HasSaveWarning));
            }
        }
    }

    public bool HasSaveWarning => !string.IsNullOrWhiteSpace(SaveWarning);

    public ObservableCollection<FsmDocument> Machines { get; }

    public ObservableCollection<ParseIssue> Issues { get; } = new();

    public SimulatorViewModel Simulator { get; } = new();

    public FsmDocument? SelectedMachine
    {
        get => _selectedMachine;
        set
        {
            if (!SetProperty(ref _selectedMachine, value))
            {
                return;
            }

            _state.ActiveMachineId = value?.Id;
            RefreshSavedEventCycleNames();
            if (!_isLoading)
            {
                _isLoading = true;
                Source = value?.Source ?? string.Empty;
                _isLoading = false;
                Parse(resetSimulator: true);
                SaveWorkspace();
            }

            RaiseMachineCommands();
            OnPropertyChanged(nameof(HasSelectedMachine));
            OnPropertyChanged(nameof(SimulatorCurrentStateBrush));
            OnPropertyChanged(nameof(SimulatorCurrentStateTextBrush));
        }
    }

    public bool HasSelectedMachine => SelectedMachine is not null;

    public ObservableCollection<SavedEventCycleOption> SavedEventCycleNames { get; } = new();

    public bool IsSavedCycleMode
    {
        get => _isSavedCycleMode;
        private set
        {
            if (SetProperty(ref _isSavedCycleMode, value))
            {
                OnPropertyChanged(nameof(CycleModeButtonLabel));
            }
        }
    }

    public string CycleModeButtonLabel => IsSavedCycleMode ? "Edit cycle" : "Saved cycles";

    public string? SelectedSavedEventCycleName
    {
        get => _selectedSavedEventCycleName;
        set
        {
            if (!SetProperty(ref _selectedSavedEventCycleName, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasSelectedSavedEventCycle));
            if (!string.IsNullOrWhiteSpace(value) && TryGetSavedEventCycle(value, out var cycle))
            {
                Simulator.AutoEvents = cycle;
                Simulator.CloseCycleEventSuggestions();
            }
        }
    }

    public bool HasSavedEventCycles => SavedEventCycleNames.Count > 0;
    public bool HasSelectedSavedEventCycle => !string.IsNullOrWhiteSpace(SelectedSavedEventCycleName);

    public int StateColorsVersion => _stateColorsVersion;

    public Brush SimulatorCurrentStateBrush
    {
        get
        {
            var colorValue = GetStateColor(Simulator.CurrentState);
            if (!string.IsNullOrWhiteSpace(colorValue))
            {
                try
                {
                    var color = (Color)ColorConverter.ConvertFromString(colorValue);
                    return new SolidColorBrush(color);
                }
                catch (FormatException)
                {
                    // Match graph rendering for invalid colors in legacy workspace data.
                }
            }

            return Application.Current?.TryFindResource("AccentBrush") as Brush ?? Brushes.Teal;
        }
    }

    public Brush SimulatorCurrentStateTextBrush =>
        string.Equals(Theme, "Light", StringComparison.OrdinalIgnoreCase)
            ? Application.Current?.TryFindResource("TextBrush") as Brush ?? Brushes.Black
            : SimulatorCurrentStateBrush;

    public int StatePositionsVersion => _statePositionsVersion;

    public string? GetStateColor(string stateName) =>
        SelectedMachine?.StateColors.GetValueOrDefault(stateName);

    public StatePosition? GetStatePosition(string stateName) =>
        SelectedMachine?.StatePositions.GetValueOrDefault(stateName);

    public void SetStateColor(string stateName, string? color)
    {
        if (SelectedMachine is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(color))
        {
            SelectedMachine.StateColors.Remove(stateName);
        }
        else
        {
            SelectedMachine.StateColors[stateName] = color;
        }

        _stateColorsVersion++;
        OnPropertyChanged(nameof(StateColorsVersion));
        OnPropertyChanged(nameof(SimulatorCurrentStateBrush));
        OnPropertyChanged(nameof(SimulatorCurrentStateTextBrush));
        SaveWorkspace();
    }

    /// <summary>
    /// Persists a dragged graph position. Coordinates are canvas-space values
    /// so the same layout survives zooming, panning and reloading.
    /// </summary>
    public void MoveState(string stateName, double x, double y)
    {
        if (SelectedMachine is null)
        {
            return;
        }

        SelectedMachine.StatePositions[stateName] = new StatePosition
        {
            X = Math.Round(x, 1),
            Y = Math.Round(y, 1)
        };

        _statePositionsVersion++;
        OnPropertyChanged(nameof(StatePositionsVersion));
        SaveWorkspace();
    }

    /// <summary>Clears manual positions so the deterministic layered layout runs again.</summary>
    public void AutoLayout()
    {
        if (SelectedMachine is null)
        {
            return;
        }

        SelectedMachine.StatePositions.Clear();
        _statePositionsVersion++;
        OnPropertyChanged(nameof(StatePositionsVersion));
        SaveWorkspace();
    }

    public string? AddState(StateEdit edit, string? color)
    {
        if (SelectedMachine is null)
        {
            return "Select a machine before adding a state.";
        }

        try
        {
            var updated = _sourceEditor.AddState(Source, edit);
            var error = ApplyStateSource(updated, "add");
            if (error is not null)
            {
                return error;
            }

            if (!string.IsNullOrWhiteSpace(edit.Name))
            {
                SetStateColor(edit.Name, color);
            }

            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    public string? UpdateState(string originalName, StateEdit edit, string? color)
    {
        if (SelectedMachine is null)
        {
            return "Select a machine before editing a state.";
        }

        try
        {
            var updated = _sourceEditor.UpdateState(Source, originalName, edit);
            var error = ApplyStateSource(updated, "update");
            if (error is not null)
            {
                return error;
            }

            if (!string.Equals(originalName, edit.Name, StringComparison.Ordinal))
            {
                RenameStateMetadata(originalName, edit.Name);
            }

            SetStateColor(edit.Name, color);

            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    public string? DeleteState(string name)
    {
        if (SelectedMachine is null)
        {
            return "Select a machine before deleting a state.";
        }

        try
        {
            var updated = _sourceEditor.DeleteState(Source, name);
            var error = ApplyStateSource(updated, "delete");
            if (error is not null)
            {
                return error;
            }

            RemoveStateMetadata(name);
            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    public string? SetStateAsInitial(string name)
    {
        if (SelectedMachine is null)
        {
            return "Select a machine before changing its initial state.";
        }

        try
        {
            return ApplyStateSource(_sourceEditor.SetInitialState(Source, name), "mark as initial");
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    public void SetSimulatorCurrentState(string stateName) =>
        Simulator.SetCurrentState(stateName);

    private string? ApplyStateSource(string source, string action)
    {
        var result = _parser.Parse(source);
        if (!result.Success)
        {
            var issue = result.Issues.FirstOrDefault(candidate => candidate.Severity == ParseIssueSeverity.Error)
                        ?? result.Issues.FirstOrDefault();
            return issue is null
                ? $"Could not {action} the state because the edited DSL is invalid."
                : $"Could not {action} the state: {issue.Message}";
        }

        Source = source;
        _saveTimer.Stop();
        SaveWorkspace();
        return null;
    }

    private void RenameStateMetadata(string originalName, string newName)
    {
        if (SelectedMachine is null)
        {
            return;
        }

        var changed = false;
        if (SelectedMachine.StateColors.Remove(originalName, out var color))
        {
            SelectedMachine.StateColors[newName] = color;
            changed = true;
        }

        if (SelectedMachine.StatePositions.Remove(originalName, out var position))
        {
            SelectedMachine.StatePositions[newName] = position;
            changed = true;
        }

        if (!changed)
        {
            return;
        }

        _stateColorsVersion++;
        _statePositionsVersion++;
        OnPropertyChanged(nameof(StateColorsVersion));
        OnPropertyChanged(nameof(StatePositionsVersion));
        OnPropertyChanged(nameof(SimulatorCurrentStateBrush));
        OnPropertyChanged(nameof(SimulatorCurrentStateTextBrush));
        SaveWorkspace();
    }

    private void RemoveStateMetadata(string name)
    {
        if (SelectedMachine is null)
        {
            return;
        }

        var changed = SelectedMachine.StateColors.Remove(name);
        changed |= SelectedMachine.StatePositions.Remove(name);
        if (!changed)
        {
            return;
        }

        _stateColorsVersion++;
        _statePositionsVersion++;
        OnPropertyChanged(nameof(StateColorsVersion));
        OnPropertyChanged(nameof(StatePositionsVersion));
        OnPropertyChanged(nameof(SimulatorCurrentStateBrush));
        OnPropertyChanged(nameof(SimulatorCurrentStateTextBrush));
        SaveWorkspace();
    }

    /// <summary>
    /// Single entry path from DSL text to derived issues/definition and debounced
    /// autosave; any new edit path must pass through here (or call Parse() explicitly).
    /// </summary>
    public string Source
    {
        get => _source;
        set
        {
            if (!SetProperty(ref _source, value) || _isLoading)
            {
                return;
            }

            // With no selected machine there is no document to own the edit.
            // The editor is disabled in this state; guard the view model too so
            // no stray binding update can arm autosave with nowhere to save.
            if (SelectedMachine is null)
            {
                return;
            }

            SelectedMachine.Source = value;
            SelectedMachine.UpdatedAt = DateTimeOffset.UtcNow;

            Parse();
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    public FsmDefinition? Definition
    {
        get => _definition;
        private set => SetProperty(ref _definition, value);
    }

    public bool TopToBottom
    {
        get => _topToBottom;
        private set => SetProperty(ref _topToBottom, value);
    }

    /// <summary>
    /// Graph zoom level. The view owns the transform; this property mirrors it
    /// into the saved workspace so the graph reopens at the same scale.
    /// </summary>
    public double Zoom
    {
        get => _zoom;
        set
        {
            var clamped = Math.Clamp(value, 0.5, 2.5);
            if (!SetProperty(ref _zoom, clamped))
            {
                return;
            }

            _state.Settings.Zoom = clamped;
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    public string Theme
    {
        get => _theme;
        private set
        {
            if (SetProperty(ref _theme, value))
            {
                OnPropertyChanged(nameof(SimulatorCurrentStateTextBrush));
            }
        }
    }

    public IReadOnlyList<string> ThemeOptions { get; } =
        ThemeChoices.Select(choice => choice.Label).ToArray();

    public string SelectedTheme
    {
        get => LabelForTheme(Theme);
        set => SetTheme(IdForTheme(value));
    }

    private static string NormalizeTheme(string? theme)
    {
        if (string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase))
        {
            return "Light";
        }

        if (string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase))
        {
            return "Dark";
        }

        return "SaltPepper";
    }

    private static string LabelForTheme(string theme) =>
        ThemeChoices.FirstOrDefault(choice => string.Equals(choice.Id, theme, StringComparison.Ordinal)).Label
        ?? ThemeChoices[0].Label;

    private static string IdForTheme(string? label) =>
        ThemeChoices.FirstOrDefault(choice => string.Equals(choice.Label, label, StringComparison.Ordinal)).Id
        ?? ThemeChoices[0].Id;

    private void SetTheme(string theme)
    {
        if (string.Equals(Theme, theme, StringComparison.Ordinal))
        {
            OnPropertyChanged(nameof(SelectedTheme));
            return;
        }

        ThemeManager.Apply(theme);
        Theme = theme;
        OnPropertyChanged(nameof(SelectedTheme));
        SaveWorkspace();
    }

    public bool HasIssues => Issues.Count > 0;

    public ICommand NewMachineCommand { get; }
    public ICommand DeleteMachineCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ExportDslCommand { get; }
    public ICommand ExportJsonCommand { get; }
    public ICommand ToggleLayoutCommand { get; }
    public ICommand AutoLayoutCommand { get; }
    public ICommand ToggleCycleModeCommand { get; }
    public ICommand LogoutCommand { get; }
    public ICommand ResetLocalDataCommand { get; }

    /// <summary>
    /// Rebuilds Issues before Definition. With resetSimulator = true (machine
    /// switch/delete) clears the runtime; otherwise keeps the last valid session
    /// through a transient parse error.
    /// </summary>
    private void Parse(bool resetSimulator = false)
    {
        var result = _parser.Parse(Source);

        Issues.Clear();
        foreach (var issue in result.Issues)
        {
            Issues.Add(issue);
        }

        OnPropertyChanged(nameof(HasIssues));

        if (result.Success && result.Definition is not null)
        {
            Definition = result.Definition;

            if (resetSimulator)
            {
                Simulator.SetSimulator(new FsmSimulator(result.Definition));
            }
            else
            {
                Simulator.ApplyDefinition(result.Definition);
            }
        }
        else if (resetSimulator)
        {
            // A machine switch or deletion is a hard boundary: stale graph and
            // runtime state must not leak into the newly selected document.
            Definition = null;
            Simulator.SetSimulator(null);
        }
        // A transient parse error while typing keeps the last valid definition
        // and simulator session alive; the Issues list shows what must be fixed.
    }

    private void ToggleCycleMode()
    {
        IsSavedCycleMode = !IsSavedCycleMode;
        Simulator.CloseCycleEventSuggestions();
    }

    private void NewMachine()
    {
        var baseName = $"Machine{Machines.Count + 1}";
        var name = baseName;
        var suffix = 2;
        while (Machines.Any(machine => string.Equals(machine.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{baseName}_{suffix++}";
        }

        var machine = new FsmDocument
        {
            Name = name,
            Source = $$"""
                fsm {{name}} {
                  [*] --> Idle

                  state Idle
                  state Done

                  Idle --> Done : finish
                }
                """
        };

        Machines.Add(machine);
        _state.Normalize();
        SelectedMachine = machine;
        SaveWorkspace();
    }

    private void DeleteMachine()
    {
        if (SelectedMachine is null)
        {
            return;
        }

        var result = MessageBox.Show(
            $"Delete '{SelectedMachine.Name}'? This cannot be undone.",
            "PlayState",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        var index = Machines.IndexOf(SelectedMachine);
        Machines.Remove(SelectedMachine);
        SelectedMachine = Machines.Count == 0 ? null : Machines[Math.Min(index, Machines.Count - 1)];
        SaveWorkspace();
    }

    public bool TryPrepareEventCycleForSave(out string cycle, out string preview)
    {
        cycle = string.Empty;
        preview = string.Empty;
        if (SelectedMachine is null)
        {
            return false;
        }

        var events = ParseEventCycle(Simulator.AutoEvents);
        if (events.Length == 0)
        {
            Simulator.ReportStatus("Enter one or more comma-separated events before saving a cycle.");
            return false;
        }

        var availableEvents = new HashSet<string>(
            Definition?.Transitions
                .Select(transition => transition.Event)
                .Where(eventName => !string.IsNullOrWhiteSpace(eventName))
                .Select(eventName => eventName!.Trim())
                ?? Enumerable.Empty<string>(),
            StringComparer.Ordinal);
        var unknownEvent = events.FirstOrDefault(eventName => !availableEvents.Contains(eventName));
        if (unknownEvent is not null)
        {
            Simulator.ReportStatus($"'{unknownEvent}' is not an event in this machine.");
            return false;
        }

        cycle = string.Join(", ", events);
        preview = string.Join(" -> ", events);
        return true;
    }

    public void SaveEventCycle(string name)
    {
        if (SelectedMachine is null || !TryPrepareEventCycleForSave(out var cycle, out var preview))
        {
            return;
        }

        name = name.Trim();
        if (name.Length == 0 || name.Contains(':'))
        {
            Simulator.ReportStatus("Enter a cycle name without a colon.");
            return;
        }

        if (SelectedMachine.SavedEventCycles.Keys.Any(label =>
                string.Equals(ExtractSavedCycleName(label), name, StringComparison.OrdinalIgnoreCase)))
        {
            Simulator.ReportStatus($"A cycle named '{name}' already exists.");
            return;
        }

        var label = $"{name}: {preview}";
        SelectedMachine.SavedEventCycles[label] = cycle;
        SelectedMachine.DefaultEventCycleSeeded = true;
        SelectedMachine.UpdatedAt = DateTimeOffset.UtcNow;
        RefreshSavedEventCycleNames();
        SelectedSavedEventCycleName = label;
        SaveWorkspace();
        Simulator.ReportStatus($"Saved cycle '{label}'.");
    }

    public void DeleteSavedEventCycle(string label)
    {
        if (SelectedMachine is null)
        {
            return;
        }

        var existingLabel = SelectedMachine.SavedEventCycles.Keys.FirstOrDefault(savedLabel =>
            string.Equals(savedLabel, label, StringComparison.OrdinalIgnoreCase));
        if (existingLabel is null)
        {
            Simulator.ReportStatus("The selected saved cycle is no longer available.");
            return;
        }

        SelectedMachine.SavedEventCycles.Remove(existingLabel);
        SelectedMachine.DefaultEventCycleSeeded = true;
        SelectedMachine.UpdatedAt = DateTimeOffset.UtcNow;
        RefreshSavedEventCycleNames();
        SaveWorkspace();
        Simulator.ReportStatus($"Deleted saved cycle '{existingLabel}'.");
    }

    private void RefreshSavedEventCycleNames()
    {
        SelectedSavedEventCycleName = null;
        SavedEventCycleNames.Clear();
        if (SelectedMachine is not null)
        {
            foreach (var savedCycle in SelectedMachine.SavedEventCycles.OrderBy(
                         item => ExtractSavedCycleName(item.Key), StringComparer.OrdinalIgnoreCase))
            {
                var events = ParseEventCycle(savedCycle.Value);
                var fullCycle = string.Join(" -> ", events);
                SavedEventCycleNames.Add(new SavedEventCycleOption(
                    savedCycle.Key,
                    ExtractSavedCycleName(savedCycle.Key),
                    BuildCyclePreview(events, fullCycle, 32),
                    fullCycle));
            }
        }

        OnPropertyChanged(nameof(HasSavedEventCycles));
    }

    private bool TryGetSavedEventCycle(string name, out string cycle)
    {
        if (SelectedMachine is not null)
        {
            foreach (var savedCycle in SelectedMachine.SavedEventCycles)
            {
                if (string.Equals(savedCycle.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    cycle = savedCycle.Value;
                    return true;
                }
            }
        }

        cycle = string.Empty;
        return false;
    }

    private void Simulator_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SimulatorViewModel.CurrentState))
        {
            OnPropertyChanged(nameof(SimulatorCurrentStateBrush));
            OnPropertyChanged(nameof(SimulatorCurrentStateTextBrush));
        }

        if (e.PropertyName == nameof(SimulatorViewModel.AutoEvents) &&
            !string.IsNullOrWhiteSpace(SelectedSavedEventCycleName) &&
            TryGetSavedEventCycle(SelectedSavedEventCycleName, out var savedCycle) &&
            !EventCyclesEqual(savedCycle, Simulator.AutoEvents))
        {
            SelectedSavedEventCycleName = null;
        }
    }

    private static string[] ParseEventCycle(string? value) =>
        (value ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(eventName => !string.IsNullOrWhiteSpace(eventName))
        .ToArray();

    private static string ExtractSavedCycleName(string label)
    {
        var separatorIndex = label.IndexOf(": ", StringComparison.Ordinal);
        return separatorIndex > 0 ? label[..separatorIndex] : label;
    }

    private static string MiddleTruncate(string value, int maxLength)
    {
        if (value.Length <= maxLength)
        {
            return value;
        }

        const string ellipsis = " … ";
        var remaining = maxLength - ellipsis.Length;
        var prefixLength = (remaining + 1) / 2;
        var suffixLength = remaining - prefixLength;
        return value[..prefixLength] + ellipsis + value[^suffixLength..];
    }

    private static string BuildCyclePreview(string[] events, string fullCycle, int maxLength)
    {
        if (fullCycle.Length <= maxLength)
        {
            return fullCycle;
        }

        if (events.Length >= 3)
        {
            var endsOnly = $"{events[0]} → … → {events[^1]}";
            if (endsOnly.Length <= maxLength)
            {
                return endsOnly;
            }
        }

        return MiddleTruncate(fullCycle, maxLength);
    }

    private static bool EventCyclesEqual(string? left, string? right) =>
        ParseEventCycle(left).SequenceEqual(ParseEventCycle(right), StringComparer.Ordinal);

    private void Import()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "PlayState FSM (*.fsm;*.json)|*.fsm;*.json|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            FsmDocument machine;
            if (dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                machine = JsonFileStore.Read<FsmDocument>(dialog.FileName)
                          ?? throw new InvalidDataException("The JSON file did not contain a machine.");
            }
            else
            {
                machine = new FsmDocument
                {
                    Name = Path.GetFileNameWithoutExtension(dialog.FileName),
                    Source = File.ReadAllText(dialog.FileName)
                };
            }

            if (machine.Source is null)
            {
                machine.Source = string.Empty;
            }
            machine.StateColors ??= new Dictionary<string, string>(StringComparer.Ordinal);
            machine.StatePositions ??= new Dictionary<string, StatePosition>(StringComparer.Ordinal);
            machine.SavedEventCycles ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            machine.Name = UniqueMachineName(machine.Name);
            machine.Id = Guid.NewGuid();
            machine.UpdatedAt = DateTimeOffset.UtcNow;

            var check = _parser.Parse(machine.Source);
            if (!check.Success)
            {
                MessageBox.Show(
                    "Import failed:\n" + string.Join("\n", check.Issues.Select(issue => issue.ToString())),
                    "PlayState",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            Machines.Add(machine);
            _state.Normalize();
            SelectedMachine = machine;
            SaveWorkspace();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show($"Import failed: {exception.Message}", "PlayState", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportDsl()
    {
        if (SelectedMachine is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "PlayState FSM (*.fsm)|*.fsm",
            FileName = SafeFileName(SelectedMachine.Name) + ".fsm"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, Source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show($"Export failed: {exception.Message}", "PlayState", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportJson()
    {
        if (SelectedMachine is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "PlayState JSON (*.json)|*.json",
            FileName = SafeFileName(SelectedMachine.Name) + ".json"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            JsonFileStore.WriteAtomic(dialog.FileName, SelectedMachine);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show($"Export failed: {exception.Message}", "PlayState", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ToggleLayout()
    {
        if (SelectedMachine is not null && SelectedMachine.StatePositions.Count > 0)
        {
            foreach (var position in SelectedMachine.StatePositions.Values)
            {
                position.Transpose(GraphOriginX, GraphOriginY);
            }

            _statePositionsVersion++;
            OnPropertyChanged(nameof(StatePositionsVersion));
        }

        TopToBottom = !TopToBottom;
        SaveWorkspace();
    }

    private void ResetLocalData()
    {
        var first = MessageBox.Show(
            "Delete the local account and every saved machine? This cannot be undone.",
            "PlayState",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (first != MessageBoxResult.Yes)
        {
            return;
        }

        var second = MessageBox.Show(
            "Are you sure? PlayState will rebuild the starter workspace.",
            "PlayState",
            MessageBoxButton.YesNo,
            MessageBoxImage.Stop);

        if (second != MessageBoxResult.Yes)
        {
            return;
        }

        // Stop a pending autosave while files are removed. Deletion is
        // synchronous on the UI thread, so no timer tick can recreate
        // workspace.json mid-reset; if a deletion fails, re-arm the save.
        var saveWasPending = _saveTimer.IsEnabled;
        _saveTimer.Stop();

        var failures = new List<string>();

        void Delete(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                failures.Add($"'{path}': {exception.Message}");
            }
        }

        Delete(StoragePaths.AccountFile);
        Delete(StoragePaths.AccountFile + ".tmp");
        Delete(StoragePaths.AccountBackupFile);
        Delete(StoragePaths.WorkspaceFile);
        Delete(StoragePaths.WorkspaceBackupFile);
        Delete(StoragePaths.WorkspaceFile + ".tmp");

        if (failures.Count > 0)
        {
            if (saveWasPending)
            {
                _saveTimer.Start();
            }

            MessageBox.Show(
                "Local data was not fully reset:\n" + string.Join("\n", failures),
                "PlayState",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        // Only tear down the live simulator once the reset can actually
        // complete; a failed reset must leave playback untouched.
        Simulator.Shutdown();
        PfpStorage.ClearDirectory(PfpStorage.PfpDirectory);
        LocalDataReset?.Invoke(this, EventArgs.Empty);
    }

    private string UniqueMachineName(string proposed)
    {
        var baseName = string.IsNullOrWhiteSpace(proposed) ? "Imported" : proposed.Trim();
        var name = baseName;
        var suffix = 2;

        while (Machines.Any(machine => string.Equals(machine.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{baseName} ({suffix++})";
        }

        return name;
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(character => invalid.Contains(character) ? '_' : character).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "machine" : cleaned;
    }

    /// <summary>
    /// Writes any pending editor change before the window closes. Returns
    /// false when the save failed so the window can stay open and retry.
    /// </summary>
    public bool FlushPendingSave()
    {
        // Only a real editor edit or a previous failed save arms a flush.
        // Closing an otherwise untouched session must not overwrite
        // unreadable files that recovery deliberately left in place.
        if (!_saveTimer.IsEnabled && !_pendingCloseSave && !HasSaveWarning)
        {
            return true;
        }

        _saveTimer.Stop();
        _pendingCloseSave = true;
        SaveWorkspace();

        if (HasSaveWarning)
        {
            MessageBox.Show(
                $"{SaveWarning}\n\nPlayState will stay open so the edit is not lost. Check that {StoragePaths.AppDataDirectory} is writable, then close again to retry.",
                "PlayState", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Persists _state, whose Machines collection is shared with the UI so
    /// in-place edits are captured; clears _preserveBackupOnSave only after a
    /// successful write so a failed recovery save cannot lose the good backup.
    /// </summary>
    private void SaveWorkspace()
    {
        if (_isLoading)
        {
            return;
        }

        _state.Settings.Theme = Theme;
        _state.Settings.LayoutDirection = TopToBottom ? "TB" : "LR";

        try
        {
            JsonFileStore.WriteAtomic(StoragePaths.WorkspaceFile, _state, _preserveBackupOnSave);
            _preserveBackupOnSave = false;
            _pendingCloseSave = false;
            SaveWarning = string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            SaveWarning = $"Workspace changes were not saved: {exception.Message} Ensure {StoragePaths.AppDataDirectory} is writable, then try again.";
        }
    }

    private void RaiseMachineCommands()
    {
        (DeleteMachineCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (ExportDslCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (ExportJsonCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (AutoLayoutCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }
}

public sealed record SavedEventCycleOption(string Label, string Name, string Preview, string FullCycle);
