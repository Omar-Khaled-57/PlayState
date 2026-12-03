using System.Collections.ObjectModel;
using PlayState.Core.Examples;
using PlayState.Core.Models;
using PlayState.Core.Parsing;

namespace PlayState.Core.Storage;

public sealed class WorkspaceState
{
    public int SchemaVersion { get; set; } = 1;
    public ObservableCollection<FsmDocument> Machines { get; set; } = new();
    public Guid? ActiveMachineId { get; set; }
    public AppSettings Settings { get; set; } = new();
    public bool BuiltInExamplesAdded { get; set; }

    // JSON can deserialize [null] into the collection despite the non-nullable
    // element type, so validate each document before letting the UI use it.
    public bool IsSupported =>
        SchemaVersion == 1 &&
        Machines is not null &&
        Machines.All(machine => machine is not null && machine.Name is not null && machine.Source is not null) &&
        Settings is not null;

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

public sealed class AppSettings
{
    public string Theme { get; set; } = "SaltPepper";
    public string LayoutDirection { get; set; } = "TB";
    public double Zoom { get; set; } = 1.0;
}
