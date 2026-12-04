using PlayState.Core.Editing;
using PlayState.Core.Parsing;

namespace PlayState.Core.Tests;

public class FsmSourceEditorTests
{
    private const string Machine = """
        fsm Door {
          [*] --> Locked

          state Locked: "Door secured" {
            entry / beep()
          }
          state Unlocked

          Locked --> Unlocked : valid_key
          Unlocked --> Locked : lock_cmd
        }
        """;

    [Fact]
    public void AddState_appends_valid_declaration_and_keeps_machine_parseable()
    {
        var editor = new FsmSourceEditor();

        var updated = editor.AddState(Machine, new StateEdit
        {
            Name = "Jammed",
            Description = "Key is stuck",
            EntryActions = ["alert()"],
            ExitActions = ["clear()"]
        });

        var result = new FsmParser().Parse(updated);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        Assert.Contains(result.Definition!.States, state => state.Name == "Jammed");
        var jammed = result.Definition.States.Single(state => state.Name == "Jammed");
        Assert.Equal("Key is stuck", jammed.Description);
        Assert.Equal("alert()", jammed.EntryActions.Single());
        Assert.Equal("clear()", jammed.ExitActions.Single());
        Assert.Equal("Locked", result.Definition.InitialState);
    }

    [Fact]
    public void AddState_marks_new_state_initial_when_requested()
    {
        var editor = new FsmSourceEditor();

        var updated = editor.AddState(Machine, new StateEdit { Name = "Start", MakeInitial = true });
        var result = new FsmParser().Parse(updated);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        Assert.Equal("Start", result.Definition!.InitialState);
    }

    [Fact]
    public void AddState_adds_initial_marker_to_machine_without_one()
    {
        const string bare = """
            fsm Bare {
              state Idle
            }
            """;
        var editor = new FsmSourceEditor();

        var updated = editor.AddState(bare, new StateEdit { Name = "Ready" });
        var result = new FsmParser().Parse(updated);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        Assert.Equal("Ready", result.Definition!.InitialState);
    }

    [Fact]
    public void UpdateState_renames_references_and_initial_marker()
    {
        var editor = new FsmSourceEditor();

        var updated = editor.UpdateState(Machine, "Locked", new StateEdit
        {
            Name = "Secured",
            Description = "Door secured"
        });
        var result = new FsmParser().Parse(updated);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        Assert.Equal("Secured", result.Definition!.InitialState);
        Assert.DoesNotContain(result.Definition.States, state => state.Name == "Locked");
        Assert.Contains(result.Definition.Transitions, transition => transition.From == "Secured" && transition.To == "Unlocked");
        Assert.Contains(result.Definition.Transitions, transition => transition.From == "Unlocked" && transition.To == "Secured");
    }

    [Fact]
    public void UpdateState_renames_target_reference_written_directly_against_the_colon()
    {
        const string compact = """
            fsm Compact {
              [*] --> A
              state A
              state Locked
              A --> Locked: go
            }
            """;
        var editor = new FsmSourceEditor();

        var updated = editor.UpdateState(compact, "Locked", new StateEdit { Name = "Secured" });
        var result = new FsmParser().Parse(updated);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        Assert.Contains(result.Definition!.Transitions, transition => transition.From == "A" && transition.To == "Secured");
        Assert.DoesNotContain(updated, "Locked");
    }

    [Fact]
    public void UpdateState_handles_curly_quoted_description_and_keeps_machine_parseable()
    {
        const string curly = """
            fsm Curly {
              [*] --> Idle
              state Idle: “Ready”
            }
            """;
        var editor = new FsmSourceEditor();

        var updated = editor.UpdateState(curly, "Idle", new StateEdit
        {
            Name = "Ready",
            Description = "Ready"
        });
        var result = new FsmParser().Parse(updated);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        Assert.Equal("Ready", result.Definition!.InitialState);
        Assert.Equal("Ready", Assert.Single(result.Definition.States).Description);
    }

    [Fact]
    public void DeleteState_removes_transitions_and_reassigns_initial()
    {
        var editor = new FsmSourceEditor();

        var updated = editor.DeleteState(Machine, "Locked");
        var result = new FsmParser().Parse(updated);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        Assert.Equal("Unlocked", result.Definition!.InitialState);
        Assert.DoesNotContain(result.Definition.States, state => state.Name == "Locked");
        Assert.DoesNotContain(result.Definition.Transitions, transition => transition.From == "Locked" || transition.To == "Locked");
    }

    [Fact]
    public void DeleteState_refuses_to_remove_the_last_state()
    {
        const string single = """
            fsm One {
              [*] --> Idle
              state Idle
            }
            """;
        var editor = new FsmSourceEditor();

        Assert.Throws<InvalidOperationException>(() => editor.DeleteState(single, "Idle"));
    }

    [Fact]
    public void AddState_preserves_indentation_and_comments()
    {
        const string commented = """
            fsm Door {
              // keep this explanation
              [*] --> Locked

              state Locked: "Door secured"
            }
            """;
        var editor = new FsmSourceEditor();

        var updated = editor.AddState(commented, new StateEdit { Name = "Jammed" });

        Assert.Contains("  // keep this explanation", updated);
        Assert.Contains("\n  state Locked: \"Door secured\"", updated.Replace("\r\n", "\n"));
        Assert.Contains("\n  state Jammed", updated.Replace("\r\n", "\n"));
        Assert.True(new FsmParser().Parse(updated).Success);
    }

    [Fact]
    public void Invalid_names_are_rejected_before_the_source_changes()
    {
        var editor = new FsmSourceEditor();

        Assert.Throws<InvalidOperationException>(() =>
            editor.AddState(Machine, new StateEdit { Name = "has space" }));
    }

    [Fact]
    public void Add_state_emits_requested_connections()
    {
        var editor = new FsmSourceEditor();

        var updated = editor.AddState(Machine, new StateEdit
        {
            Name = "Jammed",
            EntryActions = new[] { "lock_door()" },
            ExitActions = new[] { "unlock_door()" },
            Transitions = new StateTransitionEdit[]
            {
                new() { Other = "Locked", Event = "jam", Guard = "has_power", Action = "alarm()", Incoming = false },
                new() { Other = "Unlocked", Event = "clear", Incoming = true }
            }
        }).Replace("\r\n", "\n");

        // actions still emitted
        Assert.Contains("entry / lock_door()", updated);
        Assert.Contains("exit / unlock_door()", updated);
        // connections emitted: new -> other and other -> new
        Assert.Contains("Jammed --> Locked : jam [has_power] / alarm()", updated);
        Assert.Contains("Unlocked --> Jammed : clear", updated);
        // no longer a non-connected state; still parses
        Assert.True(new FsmParser().Parse(updated).Success);
    }

    [Fact]
    public void Add_state_connection_requires_existing_target()
    {
        var editor = new FsmSourceEditor();

        Assert.Throws<InvalidOperationException>(() =>
            editor.AddState(Machine, new StateEdit
            {
                Name = "Jammed",
                Transitions = new StateTransitionEdit[] { new() { Other = "Nope" } }
            }));
    }

    [Fact]
    public void Add_state_connection_rejects_self_loop_target()
    {
        var editor = new FsmSourceEditor();

        Assert.Throws<InvalidOperationException>(() =>
            editor.AddState(Machine, new StateEdit
            {
                Name = "Jammed",
                Transitions = new StateTransitionEdit[] { new() { Other = "Jammed" } }
            }));
    }
}
