using PlayState.Core.Examples;
using PlayState.Core.Models;
using PlayState.Core.Parsing;
using PlayState.Core.Simulation;
using PlayState.Core.Storage;

namespace PlayState.Core.Tests;

public sealed class JsonFileStoreTests : IDisposable
{
    private readonly string _directory;
    private readonly string _file;

    public JsonFileStoreTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "playstate-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _file = Path.Combine(_directory, "workspace.json");
    }

    [Fact]
    public void Write_atomic_round_trips_and_keeps_one_backup()
    {
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 1 });
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 2 });

        var current = JsonFileStore.Read<WorkspaceState>(_file);
        var backup = JsonFileStore.Read<WorkspaceState>(JsonFileStore.BackupPath(_file));

        Assert.NotNull(current);
        Assert.Equal(2, current.SchemaVersion);
        Assert.NotNull(backup);
        Assert.Equal(1, backup.SchemaVersion);
        Assert.False(File.Exists(_file + ".tmp"));
    }

    [Fact]
    public void Read_missing_file_returns_null()
    {
        Assert.Null(JsonFileStore.Read<WorkspaceState>(_file));
    }

    [Fact]
    public void Read_corrupt_file_throws_instead_of_overwriting()
    {
        File.WriteAllText(_file, "{ not json");

        Assert.Throws<InvalidDataException>(() => JsonFileStore.Read<WorkspaceState>(_file));
    }

    [Fact]
    public void Try_read_recovers_from_backup_when_primary_is_corrupt()
    {
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 1 });
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 2 });
        File.WriteAllText(_file, "{ not json");

        var recovered = JsonFileStore.TryRead<WorkspaceState>(
            _file,
            out var state,
            out var warning,
            candidate => candidate is WorkspaceState workspace && workspace.IsSupported);

        Assert.True(recovered);
        Assert.NotNull(state);
        Assert.Equal(1, state.SchemaVersion);
        Assert.NotNull(warning);
        Assert.Contains("Could not read", warning, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Recovery_write_preserves_good_backup_when_primary_is_corrupt()
    {
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 1 });
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 2 });
        File.WriteAllText(_file, "{ not json");

        Assert.True(JsonFileStore.TryRead<WorkspaceState>(
            _file,
            out var recovered,
            out _,
            candidate => candidate is WorkspaceState workspace && workspace.IsSupported));
        Assert.NotNull(recovered);

        JsonFileStore.WriteAtomic(_file, recovered, preserveBackup: true);

        var current = JsonFileStore.Read<WorkspaceState>(_file);
        var backup = JsonFileStore.Read<WorkspaceState>(JsonFileStore.BackupPath(_file));
        Assert.NotNull(current);
        Assert.Equal(1, current.SchemaVersion);
        Assert.NotNull(backup);
        Assert.Equal(1, backup.SchemaVersion);
    }

    [Fact]
    public void Try_read_rejects_unsupported_schema_and_uses_backup()
    {
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 1 });
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 99 });

        var recovered = JsonFileStore.TryRead<WorkspaceState>(
            _file,
            out var state,
            out var warning,
            candidate => candidate is WorkspaceState workspace && workspace.IsSupported);

        Assert.True(recovered);
        Assert.NotNull(state);
        Assert.Equal(1, state.SchemaVersion);
        Assert.NotNull(warning);
    }

    [Fact]
    public void Try_read_rejects_null_machine_element_and_uses_backup()
    {
        JsonFileStore.WriteAtomic(_file, new WorkspaceState
        {
            SchemaVersion = 1,
            Machines = { new PlayState.Core.Models.FsmDocument { Name = "Good", Source = "fsm Good {\r\n}" } }
        });
        JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 2 });
        File.WriteAllText(_file, """
            {
              "schemaVersion": 1,
              "machines": [null],
              "activeMachineId": null,
              "settings": {
                "theme": "Dark",
                "layoutDirection": "TB",
                "zoom": 1.0
              }
            }
            """);

        var recovered = JsonFileStore.TryRead<WorkspaceState>(
            _file,
            out var state,
            out var warning,
            candidate => candidate is WorkspaceState workspace && workspace.IsSupported);

        Assert.True(recovered);
        Assert.NotNull(state);
        Assert.Single(state.Machines);
        Assert.NotNull(state.Machines[0]);
        Assert.NotNull(warning);
    }

    [Fact]
    public void Try_read_recovers_a_completed_temporary_file_before_falling_back_to_backup()
    {
        File.WriteAllText(_file, "{ not json");
        File.WriteAllText(JsonFileStore.BackupPath(_file), "{ still not json");
        File.WriteAllText(JsonFileStore.TemporaryPath(_file), """
            {
              "schemaVersion": 1,
              "machines": [],
              "activeMachineId": null,
              "settings": {
                "theme": "SaltPepper",
                "layoutDirection": "TB",
                "zoom": 1.0
              }
            }
            """);

        var recovered = JsonFileStore.TryRead<WorkspaceState>(
            _file,
            out var state,
            out var warning,
            candidate => candidate is WorkspaceState workspace && workspace.IsSupported);

        Assert.True(recovered);
        Assert.NotNull(state);
        Assert.True(state.IsSupported);
        Assert.NotNull(warning);
    }

    [Fact]
    public void Failed_write_removes_the_temporary_file_and_leaves_the_primary_untouched()
    {
        const string original = """{"schemaVersion":1}""";
        File.WriteAllText(_file, original);
        Directory.CreateDirectory(JsonFileStore.BackupPath(_file));

        var failure = Assert.ThrowsAny<Exception>(() =>
            JsonFileStore.WriteAtomic(_file, new WorkspaceState { SchemaVersion = 2 }));

        // Windows reports the blocked backup copy as IOException; Unix surfaces
        // the same permission failure as UnauthorizedAccessException.
        Assert.True(
            failure is IOException or UnauthorizedAccessException,
            $"Unexpected failure type: {failure.GetType().Name}");

        Assert.False(File.Exists(JsonFileStore.TemporaryPath(_file)));
        Assert.Equal(original, File.ReadAllText(_file));
    }

    [Fact]
    public void Try_read_does_not_discard_an_unrecoverable_file()
    {
        File.WriteAllText(_file, "{ not json");

        var recovered = JsonFileStore.TryRead<WorkspaceState>(_file, out var state, out var warning);

        Assert.False(recovered);
        Assert.Null(state);
        Assert.NotNull(warning);
        Assert.True(File.Exists(_file));
    }

    [Fact]
    public void Workspace_round_trips_manual_state_positions()
    {
        var workspace = new WorkspaceState { SchemaVersion = 1 };
        var machine = new FsmDocument
        {
            Name = "Door",
            Source = "fsm Door {\r\n  [*] --> Locked\r\n  state Locked\r\n}"
        };
        machine.StatePositions["Locked"] = new StatePosition { X = 128.5, Y = 74.25 };
        workspace.Machines.Add(machine);

        JsonFileStore.WriteAtomic(_file, workspace);
        var read = JsonFileStore.Read<WorkspaceState>(_file);

        Assert.NotNull(read);
        var saved = Assert.Single(read.Machines).StatePositions["Locked"];
        Assert.Equal(128.5, saved.X);
        Assert.Equal(74.25, saved.Y);
    }

    [Fact]
    public void Workspace_round_trips_saved_event_cycles_per_machine()
    {
        var workspace = new WorkspaceState { SchemaVersion = 1 };
        var machine = new FsmDocument { Name = "Door", Source = "fsm Door {\r\n}" };
        machine.SavedEventCycles["unlock -> open"] = "unlock, open";
        workspace.Machines.Add(machine);

        JsonFileStore.WriteAtomic(_file, workspace);
        var read = JsonFileStore.Read<WorkspaceState>(_file);

        Assert.NotNull(read);
        Assert.Equal("unlock, open", Assert.Single(read.Machines).SavedEventCycles["unlock -> open"]);
    }

    [Fact]
    public void Normalize_initializes_position_map_for_older_workspaces()
    {
        var workspace = new WorkspaceState { SchemaVersion = 1 };
        var machine = new FsmDocument { Name = "Old", Source = "fsm Old {\r\n}" };
        machine.StatePositions = null!;
        machine.SavedEventCycles = null!;
        workspace.Machines.Add(machine);

        workspace.Normalize();

        Assert.NotNull(machine.StatePositions);
        Assert.NotNull(machine.SavedEventCycles);
    }

    [Fact]
    public void Seeded_examples_and_existing_machines_get_reachable_default_event_cycles()
    {
        var workspace = new WorkspaceState();
        workspace.Machines.Add(new FsmDocument
        {
            Name = "Door",
            Source = """
                fsm Door {
                  [*] --> Locked
                  state Locked
                  state Open
                  Locked --> Open : unlock
                  Open --> Locked : lock
                }
                """
        });

        workspace.SeedBuiltInExamplesOnce();

        Assert.Equal(FsmExampleLibrary.All.Count + 1, workspace.Machines.Count);
        foreach (var machine in workspace.Machines)
        {
            var parsed = new FsmParser().Parse(machine.Source);
            Assert.True(parsed.Success);
            Assert.NotNull(parsed.Definition);

            var isExample = FsmExampleLibrary.All.Any(example =>
                example.Name.Equals(machine.Name, StringComparison.Ordinal) &&
                example.Source.Equals(machine.Source, StringComparison.Ordinal));
            if (isExample)
            {
                Assert.True(machine.ExampleEventRoutesSeeded);
                Assert.Contains("Default flow", machine.SavedEventCycles.Keys);
                Assert.Contains(machine.SavedEventCycles.Keys, key => key.StartsWith("Route ", StringComparison.Ordinal));
            }
            else
            {
                var savedCycle = Assert.Single(machine.SavedEventCycles);
                Assert.Equal("Default flow", savedCycle.Key);
            }

            var coveredTransitions = new HashSet<(string? From, string? Event, string? To)>();
            foreach (var cycle in machine.SavedEventCycles.Values)
            {
                var simulator = new FsmSimulator(parsed.Definition);
                foreach (var eventName in cycle.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    simulator.Post(eventName);
                    var transition = simulator.Step();
                    Assert.Equal(SimulationLogKind.Transition, transition.Kind);
                    coveredTransitions.Add((transition.FromState, transition.EventName, transition.ToState));
                }
            }

            if (isExample)
            {
                foreach (var transition in parsed.Definition.Transitions.Where(item => !string.IsNullOrWhiteSpace(item.Event)))
                {
                    Assert.Contains((transition.From, transition.Event, transition.To), coveredTransitions);
                }
            }
        }
    }

    [Fact]
    public void Normalizing_after_deleting_the_default_cycle_does_not_restore_it()
    {
        var workspace = new WorkspaceState();
        var machine = new FsmDocument
        {
            Name = "Door",
            Source = """
                fsm Door {
                  [*] --> Locked
                  state Locked
                  state Open
                  Locked --> Open : unlock
                  Open --> Locked : lock
                }
                """
        };
        workspace.Machines.Add(machine);

        workspace.Normalize();
        Assert.Single(machine.SavedEventCycles);

        machine.SavedEventCycles.Clear();
        workspace.Normalize();

        Assert.Empty(machine.SavedEventCycles);

        JsonFileStore.WriteAtomic(_file, workspace);
        var read = JsonFileStore.Read<WorkspaceState>(_file);
        Assert.NotNull(read);
        read.Normalize();
        Assert.Empty(Assert.Single(read.Machines).SavedEventCycles);
    }

    [Fact]
    public void New_workspaces_default_to_salt_and_pepper()
    {
        var settings = new AppSettings();

        Assert.Equal("SaltPepper", settings.Theme);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
