using System.Collections.ObjectModel;
using PlayState.Core.Examples;
using PlayState.Core.Models;
using PlayState.Core.Parsing;

namespace PlayState.Core.Storage;

/// <summary>
/// Root persisted workspace (`workspace.json`). `schemaVersion` = 1.
/// `machines` shares the UI collection; `activeMachineId` selects one;
/// `settings` holds theme/layout/zoom; `builtInExamplesAdded` marks that
/// built-in examples were seeded once. Written atomically by `JsonFileStore`.
/// </summary>
public sealed class WorkspaceState
{
    /// <summary>Schema version; only 1 is supported on read.</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Saved machines; same collection instance the UI mutates.</summary>
    public ObservableCollection<FsmDocument> Machines { get; set; } = new();

    /// <summary>`FsmDocument.Id` of the selected machine, or null.</summary>
    public Guid? ActiveMachineId { get; set; }

    /// <summary>Theme / layout / zoom.</summary>
    public AppSettings Settings { get; set; } = new();

    /// <summary>True once `SeedBuiltInExamplesOnce` has run; prevents re-seeding deleted examples.</summary>
    public bool BuiltInExamplesAdded { get; set; }

    // JSON can deserialize [null] into the collection despite the non-nullable
    // element type, so validate each document before letting the UI use it.
    public bool IsSupported =>
        SchemaVersion == 1 &&
        Machines is not null &&
        Machines.All(machine => machine is not null && machine.Name is not null && machine.Source is not null) &&
        Settings is not null;

    /// <summary>
    /// Adds any missing built-in examples once (never re-creates deleted or
    /// overwrites edited ones); tops up colors on unmodified examples; marks `BuiltInExamplesAdded`; `Normalize()`.
    /// </summary>
    public void SeedBuiltInExamplesOnce()
    {
        var shouldSeedMissingExamples = !BuiltInExamplesAdded;
        foreach (var example in FsmExampleLibrary.All)
        {
            var existing = Machines.FirstOrDefault(machine =>
                string.Equals(machine.Name, example.Name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                if (string.Equals(existing.Source, example.Source, StringComparison.Ordinal))
                {
                    foreach (var pair in FsmExampleLibrary.CreateMachine(example).StateColors)
                    {
                        existing.StateColors.TryAdd(pair.Key, pair.Value);
                    }
                }

                continue;
            }

            if (shouldSeedMissingExamples)
            {
                Machines.Add(FsmExampleLibrary.CreateMachine(example));
            }
        }

        BuiltInExamplesAdded = true;
        Normalize();
    }

    /// <summary>Fills nulls and seeds default/example event cycles per machine. Safe to call repeatedly.</summary>
    public void Normalize()
    {
        Machines ??= new ObservableCollection<FsmDocument>();
        Settings ??= new AppSettings();
        foreach (var machine in Machines)
        {
            machine.StateColors ??= new Dictionary<string, string>(StringComparer.Ordinal);
            machine.StatePositions ??= new Dictionary<string, StatePosition>(StringComparer.Ordinal);
            machine.SavedEventCycles ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            EnsureDefaultEventCycle(machine);
            EnsureExampleEventRoutes(machine);
        }
    }

    private static void EnsureDefaultEventCycle(FsmDocument machine)
    {
        if (machine.DefaultEventCycleSeeded)
        {
            return;
        }

        if (machine.SavedEventCycles.Count > 0)
        {
            machine.DefaultEventCycleSeeded = true;
            return;
        }

        if (string.IsNullOrWhiteSpace(machine.Source))
        {
            return;
        }

        var result = new FsmParser().Parse(machine.Source);
        if (!result.Success || result.Definition is null || string.IsNullOrWhiteSpace(result.Definition.InitialState))
        {
            return;
        }

        var definition = result.Definition;
        var currentState = definition.InitialState;
        var visitedStates = new HashSet<string>(StringComparer.Ordinal);
        var events = new List<string>();
        while (visitedStates.Add(currentState))
        {
            var transition = definition.Transitions.FirstOrDefault(candidate =>
                candidate.From.Equals(currentState, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(candidate.Event));
            if (transition is null)
            {
                break;
            }

            events.Add(transition.Event!.Trim());
            currentState = transition.To;
        }

        if (events.Count > 0)
        {
            machine.SavedEventCycles["Default flow"] = string.Join(", ", events);
        }

        machine.DefaultEventCycleSeeded = true;
    }

    private static void EnsureExampleEventRoutes(FsmDocument machine)
    {
        if (machine.ExampleEventRoutesSeeded)
        {
            return;
        }

        if (!FsmExampleLibrary.All.Any(example =>
                example.Name.Equals(machine.Name, StringComparison.OrdinalIgnoreCase) &&
                example.Source.Equals(machine.Source, StringComparison.Ordinal)))
        {
            return;
        }

        machine.ExampleEventRoutesSeeded = true;
        var result = new FsmParser().Parse(machine.Source);
        if (!result.Success || result.Definition is null || string.IsNullOrWhiteSpace(result.Definition.InitialState))
        {
            return;
        }

        var definition = result.Definition;
        var transitions = definition.Transitions
            .Where(transition => !string.IsNullOrWhiteSpace(transition.Event))
            .ToArray();
        var savedSequences = machine.SavedEventCycles.Values
            .Select(NormalizeCycle)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var visitedStates = new HashSet<string>(StringComparer.Ordinal) { definition.InitialState };
        var states = new List<string> { definition.InitialState };
        var events = new List<string>();
        var routeNumber = 1;

        void Visit(string state)
        {
            foreach (var transition in transitions.Where(item => item.From.Equals(state, StringComparison.Ordinal)))
            {
                var eventName = transition.Event!.Trim();
                events.Add(eventName);
                states.Add(transition.To);

                var cycle = string.Join(", ", events);
                if (savedSequences.Add(NormalizeCycle(cycle)))
                {
                    var statePath = string.Join(" -> ", states);
                    var label = $"Route {routeNumber++:D2}: {statePath} ({cycle})";
                    while (machine.SavedEventCycles.ContainsKey(label))
                    {
                        label += " (2)";
                    }

                    machine.SavedEventCycles[label] = cycle;
                }

                if (visitedStates.Add(transition.To))
                {
                    Visit(transition.To);
                    visitedStates.Remove(transition.To);
                }

                states.RemoveAt(states.Count - 1);
                events.RemoveAt(events.Count - 1);
            }
        }

        Visit(definition.InitialState);
    }

    private static string NormalizeCycle(string cycle) =>
        string.Join(",", cycle.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>User settings persisted in `workspace.json.settings`.</summary>
public sealed class AppSettings
{
    /// <summary>Theme id: `SaltPepper` (default), `Light`, `Dark`; applied by `ThemeManager`.</summary>
    public string Theme { get; set; } = "SaltPepper";

    /// <summary>Graph layout direction: `TB` (default) or `LR`.</summary>
    public string LayoutDirection { get; set; } = "TB";

    /// <summary>Graph zoom; clamped 0.5–2.5 by the view; restored on launch.</summary>
    public double Zoom { get; set; } = 1.0;
}
