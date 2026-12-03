using PlayState.Core.Models;
using PlayState.Core.Parsing;
using PlayState.Core.Simulation;

namespace PlayState.Core.Tests;

public class SimulatorTests
{
    private const string Machine = """
        fsm Door {
          [*] --> Locked
          state Locked
          state Unlocked
          Locked --> Unlocked : valid_key / unlock()
          Unlocked --> Locked : lock_cmd
          Locked --> Locked : bad_key [retry] / beep()
        }
        """;

    [Fact]
    public void Reset_returns_to_initial_state_and_clears_log()
    {
        var simulator = CreateSimulator();
        simulator.Post("valid_key");
        simulator.Step();

        simulator.Reset();

        Assert.Equal("Locked", simulator.CurrentState);
        Assert.Equal(0, simulator.StepCount);
        Assert.Equal(0, simulator.QueuedEventCount);
        Assert.Single(simulator.Log);
        Assert.Contains("Reset to 'Locked'", simulator.Log[0].Message);
    }

    [Fact]
    public void Step_follows_matching_transition_and_logs_action()
    {
        var simulator = CreateSimulator();
        simulator.Post("valid_key");

        var entry = simulator.Step();

        Assert.Equal("Unlocked", simulator.CurrentState);
        Assert.Equal(1, simulator.StepCount);
        Assert.Equal(SimulationLogKind.Transition, entry.Kind);
        Assert.Contains(simulator.Log, item => item.Kind == SimulationLogKind.Action && item.Message == "Action: unlock()");
    }

    [Fact]
    public void Step_without_queue_logs_info()
    {
        var simulator = CreateSimulator();

        var entry = simulator.Step();

        Assert.Equal("Locked", simulator.CurrentState);
        Assert.Equal(SimulationLogKind.Info, entry.Kind);
        Assert.Contains("No queued event", entry.Message);
    }

    [Fact]
    public void CanStep_tracks_queued_events_and_epsilon_transitions()
    {
        var simulator = CreateSimulator();
        Assert.False(simulator.CanStep);

        simulator.Post("valid_key");
        Assert.True(simulator.CanStep);

        simulator.Step();
        Assert.False(simulator.CanStep);

        var epsilon = new FsmSimulator(new FsmParser().Parse("""
            fsm Epsilon {
              [*] --> Idle
              state Idle
              state Done
              Idle --> Done
            }
            """).Definition!);
        Assert.True(epsilon.CanStep);
        epsilon.Step();
        Assert.False(epsilon.CanStep);
    }

    [Fact]
    public void IsTerminal_tracks_outgoing_transitions()
    {
        var epsilon = new FsmSimulator(new FsmParser().Parse("""
            fsm Epsilon {
              [*] --> Idle
              state Idle
              state Done
              Idle --> Done
            }
            """).Definition!);
        Assert.False(epsilon.IsTerminal);

        epsilon.Step();

        Assert.Equal("Done", epsilon.CurrentState);
        Assert.True(epsilon.IsTerminal);
    }

    [Fact]
    public void Run_can_follow_the_first_outgoing_event_in_a_cycle()
    {
        var simulator = CreateSimulator();

        Assert.Equal("valid_key", simulator.NextEventForCurrentState);
        simulator.Post(simulator.NextEventForCurrentState!);
        var first = simulator.Step();
        Assert.Equal(SimulationLogKind.Transition, first.Kind);
        Assert.Equal("Unlocked", simulator.CurrentState);

        Assert.Equal("lock_cmd", simulator.NextEventForCurrentState);
        simulator.Post(simulator.NextEventForCurrentState!);
        var second = simulator.Step();
        Assert.Equal(SimulationLogKind.Transition, second.Kind);
        Assert.Equal("Locked", simulator.CurrentState);
    }

    [Fact]
    public void Unmatched_event_is_ignored_without_changing_state()
    {
        var simulator = CreateSimulator();
        simulator.Post("nope");

        var entry = simulator.Step();

        Assert.Equal("Locked", simulator.CurrentState);
        Assert.Equal(0, simulator.StepCount);
        Assert.Equal(SimulationLogKind.Ignored, entry.Kind);
    }

    [Fact]
    public void Self_loop_records_guard_but_does_not_evaluate_it()
    {
        var simulator = CreateSimulator();
        simulator.Post("bad_key");

        var entry = simulator.Step();

        Assert.Equal("Locked", simulator.CurrentState);
        Assert.Equal(1, simulator.StepCount);
        Assert.Equal("retry", entry.Guard);
        Assert.Equal("beep()", entry.Action);
        Assert.Contains(
            simulator.Log,
            item => item.Kind == SimulationLogKind.Guard && item.Message.Contains("[retry]"));
    }

    [Fact]
    public void Update_definition_preserves_runtime_session()
    {
        var simulator = CreateSimulator();
        simulator.Post("valid_key");
        simulator.Step();
        var logCount = simulator.Log.Count;

        var editedSource = Machine.Replace("state Unlocked", "state Unlocked\n          state Idle", StringComparison.Ordinal);
        var result = new FsmParser().Parse(editedSource);
        Assert.True(result.Success, string.Join("; ", result.Issues));

        simulator.UpdateDefinition(result.Definition!);

        Assert.Equal("Unlocked", simulator.CurrentState);
        Assert.Equal(1, simulator.StepCount);
        Assert.Equal(logCount, simulator.Log.Count);
    }

    [Fact]
    public void Update_definition_moves_to_initial_state_when_current_state_is_removed()
    {
        var simulator = CreateSimulator();
        simulator.Post("valid_key");
        simulator.Step();

        var definition = new FsmDefinition
        {
            InitialState = "Locked",
            States = new[] { new StateDefinition { Name = "Locked" } },
            Transitions = Array.Empty<TransitionDefinition>()
        };

        simulator.UpdateDefinition(definition);

        Assert.Equal("Locked", simulator.CurrentState);
        Assert.Contains(simulator.Log, entry => entry.Message.Contains("no longer exists", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Step_logs_transition_and_state_actions_without_executing_them()
    {
        const string source = """
            fsm Actions {
              [*] --> Red
              state Red: "Stop" {
                entry / turn_on_red()
                exit / turn_off_red()
              }
              state Green {
                entry / turn_on_green()
              }
              Red --> Green : go / log_transition()
            }
            """;
        var result = new FsmParser().Parse(source);
        Assert.True(result.Success, string.Join("; ", result.Issues));
        var simulator = new FsmSimulator(result.Definition!);

        simulator.Post("go");
        simulator.Step();

        Assert.Contains(simulator.Log, entry => entry.Message == "Entry: turn_on_red()");
        Assert.Contains(simulator.Log, entry => entry.Message == "Exit: turn_off_red()");
        Assert.Contains(simulator.Log, entry => entry.Message == "Action: log_transition()");
        Assert.Contains(simulator.Log, entry => entry.Message == "Entry: turn_on_green()");
        Assert.DoesNotContain(simulator.Log, entry => entry.Message.Contains("Executing", StringComparison.Ordinal));
    }

    [Fact]
    public void Step_follows_eventless_transition_when_queue_is_empty()
    {
        const string source = """
            fsm Epsilon {
              [*] --> Idle
              state Idle
              state Done
              Idle --> Done
            }
            """;
        var result = new FsmParser().Parse(source);
        Assert.True(result.Success, string.Join("; ", result.Issues));
        var simulator = new FsmSimulator(result.Definition!);

        simulator.Step();

        Assert.Equal("Done", simulator.CurrentState);
        Assert.Equal(1, simulator.StepCount);
        Assert.Contains(simulator.Log, entry => entry.Message.Contains("Idle --ε--> Done", StringComparison.Ordinal));
    }

    [Fact]
    public void Step_falls_back_to_eventless_transition_for_unmatched_event()
    {
        const string source = """
            fsm Epsilon {
              [*] --> Idle
              state Idle
              state Done
              Idle --> Done
            }
            """;
        var result = new FsmParser().Parse(source);
        Assert.True(result.Success, string.Join("; ", result.Issues));
        var simulator = new FsmSimulator(result.Definition!);

        simulator.Post("unknown");
        simulator.Step();

        Assert.Equal("Done", simulator.CurrentState);
        Assert.Contains(simulator.Log, entry => entry.Message.Contains("following ε", StringComparison.Ordinal));
    }

    [Fact]
    public void Log_is_bounded_for_long_sessions()
    {
        var simulator = CreateSimulator();

        for (var index = 0; index < 520; index++)
        {
            simulator.Step();
        }

        Assert.Equal(500, simulator.Log.Count);
    }

    [Fact]
    public void SetCurrentState_jumps_to_declared_state_and_clears_queue()
    {
        var simulator = CreateSimulator();
        simulator.Post("valid_key");

        simulator.SetCurrentState("Unlocked");

        Assert.Equal("Unlocked", simulator.CurrentState);
        Assert.Equal(0, simulator.QueuedEventCount);
        Assert.Contains(simulator.Log, entry => entry.Message.Contains("Moved from 'Locked' to 'Unlocked'", StringComparison.Ordinal));
    }

    [Fact]
    public void SetCurrentState_rejects_unknown_state()
    {
        var simulator = CreateSimulator();

        Assert.Throws<ArgumentException>(() => simulator.SetCurrentState("Missing"));
        Assert.Equal("Locked", simulator.CurrentState);
    }

    private static FsmSimulator CreateSimulator()
    {
        var result = new FsmParser().Parse(Machine);
        Assert.True(result.Success, string.Join("; ", result.Issues));
        return new FsmSimulator(result.Definition!);
    }
}
