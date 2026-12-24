using PlayState.Core.Editing;
using PlayState.Core.Models;
using PlayState.Core.Parsing;
using PlayState.Core.Simulation;
using PlayState.Core.Storage;

namespace PlayState.Core.Tests;

/// <summary>
/// One annotated walkthrough of the Core state lifecycle: parse, edit DSL,
/// re-parse, simulate, rebind while simulating, persist, and reload.
/// </summary>
public sealed class StateFlowWalkthroughTests : IDisposable
{
    private const string Source = """
        fsm Door {
          [*] --> Locked

          state Locked
          state Unlocked

          Locked --> Unlocked : valid_key
          Unlocked --> Locked : lock_cmd
        }
        """;

    private readonly string _directory;
    private readonly string _file;

    public StateFlowWalkthroughTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "playstate-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _file = Path.Combine(_directory, "workspace.json");
    }

    [Fact]
    public void Dsl_edit_reparse_simulate_and_persist_keeps_state_consistent()
    {
        var parser = new FsmParser();

        // The DSL is authoritative; FsmDefinition is derived on every parse.
        var parsed = parser.Parse(Source);
        Assert.True(parsed.Success, string.Join("; ", parsed.Issues));
        Assert.Equal("Locked", parsed.Definition!.InitialState);

        // A graphical edit rewrites the DSL text, so the next parse must see the new state.
        var editedSource = new FsmSourceEditor().AddState(Source, new StateEdit { Name = "Jammed" });
        var reParsed = parser.Parse(editedSource);
        Assert.True(reParsed.Success, string.Join("; ", reParsed.Issues));
        Assert.Contains(reParsed.Definition!.States, state => state.Name == "Jammed");

        var simulator = new FsmSimulator(parsed.Definition);
        simulator.Post("valid_key");
        var transition = simulator.Step();
        Assert.Equal("Unlocked", simulator.CurrentState);
        Assert.Equal(1, simulator.StepCount);
        Assert.Equal(SimulationLogKind.Transition, transition.Kind);

        // Rebinding to the edited model keeps the live session; only a vanished
        // current state would move the simulator back to the initial state.
        simulator.UpdateDefinition(reParsed.Definition);
        Assert.Equal("Unlocked", simulator.CurrentState);
        Assert.Equal(1, simulator.StepCount);

        // Normalize backfills defaults before the document is written atomically.
        var workspace = new WorkspaceState();
        workspace.Machines.Add(new FsmDocument { Name = "Door", Source = editedSource });
        workspace.Normalize();
        JsonFileStore.WriteAtomic(_file, workspace);

        var reloaded = JsonFileStore.TryRead<WorkspaceState>(
            _file,
            out var savedWorkspace,
            out _,
            candidate => candidate is WorkspaceState state && state.IsSupported);

        Assert.True(reloaded);
        Assert.NotNull(savedWorkspace);
        var savedSource = Assert.Single(savedWorkspace.Machines).Source;
        Assert.Equal(editedSource, savedSource);
        Assert.Contains(parser.Parse(savedSource).Definition!.States, state => state.Name == "Jammed");
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
