using PlayState.Core.Parsing;

namespace PlayState.Core.Tests;

public class ParserTests
{
    private const string ValidMachine = """
        fsm TrafficLight {
          [*] --> Red

          state Red: "Stop signal" {
            entry / turn_on_red()
            exit / turn_off_red()
          }
          state Yellow
          state Green

          Red --> Green : timer_expired
          Green --> Yellow : timer_expired / log_yellow()
          Yellow --> Red : timer_expired [can_reset]
        }
        """;

    [Fact]
    public void Parses_valid_machine()
    {
        var result = new FsmParser().Parse(ValidMachine);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        Assert.Equal("TrafficLight", result.Definition!.Name);
        Assert.Equal("Red", result.Definition.InitialState);
        Assert.Equal(3, result.Definition.States.Count);

        var red = result.Definition.States.Single(state => state.Name == "Red");
        Assert.Equal("Stop signal", red.Description);
        Assert.Equal("turn_on_red()", Assert.Single(red.EntryActions));
        Assert.Equal("turn_off_red()", Assert.Single(red.ExitActions));

        var green = result.Definition.Transitions.Single(transition => transition.From == "Green");
        Assert.Equal("log_yellow()", green.Action);

        var yellow = result.Definition.Transitions.Single(transition => transition.From == "Yellow");
        Assert.Equal("can_reset", yellow.Guard);
    }

    [Fact]
    public void Parses_curly_quoted_state_description()
    {
        var result = new FsmParser().Parse("""
            fsm Quotes {
              [*] --> Idle
              state Idle: “Ready to go”
            }
            """);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        var idle = Assert.Single(result.Definition!.States);
        Assert.Equal("Ready to go", idle.Description);
    }

    [Fact]
    public void Reports_empty_guard_instead_of_dropping_it()
    {
        var result = new FsmParser().Parse("""
            fsm Guards {
              [*] --> Idle
              state Idle
              Idle --> Idle : go []
            }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("Guard condition cannot be empty"));
    }

    [Fact]
    public void Keeps_brackets_in_action_text_out_of_guard()
    {
        var result = new FsmParser().Parse("""
            fsm Actions {
              [*] --> Idle
              state Idle
              Idle --> Idle : go / set(items[0])
            }
            """);

        Assert.True(result.Success, string.Join("; ", result.Issues));
        var transition = Assert.Single(result.Definition!.Transitions);
        Assert.Equal("go", transition.Event);
        Assert.Null(transition.Guard);
        Assert.Equal("set(items[0])", transition.Action);
    }

    [Fact]
    public void Reports_multiple_guards_instead_of_corrupt_event_name()
    {
        var result = new FsmParser().Parse("""
            fsm Guards {
              [*] --> Idle
              state Idle
              Idle --> Idle : go [first] [second]
            }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("Only one guard"));
    }

    [Fact]
    public void Reports_missing_initial_state()
    {
        var result = new FsmParser().Parse("fsm Broken {\n  state Idle\n}\n");

        Assert.False(result.Success);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("Missing initial state"));
    }

    [Fact]
    public void Reports_unknown_transition_target()
    {
        var result = new FsmParser().Parse("""
            fsm Broken {
              [*] --> Idle
              state Idle
              Idle --> Missing : go
            }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("Unknown target state 'Missing'"));
    }

    [Fact]
    public void Reports_duplicate_state()
    {
        var result = new FsmParser().Parse("""
            fsm Broken {
              [*] --> Idle
              state Idle
              state Idle
            }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("Duplicate state 'Idle'"));
    }

    [Fact]
    public void Reports_duplicate_state_at_name_column()
    {
        var result = new FsmParser().Parse("""
            fsm Broken {
              [*] --> Idle
              state Idle
              state Idle
            }
            """);

        var issue = Assert.Single(result.Issues, issue => issue.Message.Contains("Duplicate state"));
        Assert.Equal(4, issue.Line);
        Assert.Equal(9, issue.Column);
    }

    [Fact]
    public void Reports_undeclared_initial_state_at_name_column()
    {
        var result = new FsmParser().Parse("""
            fsm Broken {
              [*] --> Missing
              state Idle
            }
            """);

        var issue = Assert.Single(result.Issues, issue => issue.Message.Contains("Initial state"));
        Assert.Equal(2, issue.Line);
        Assert.Equal(11, issue.Column);
    }

    [Fact]
    public void Reports_unknown_transition_endpoint_at_token_column()
    {
        var result = new FsmParser().Parse("""
            fsm Broken {
              [*] --> Idle
              state Idle
              Idle --> Missing : go
            }
            """);

        var issue = Assert.Single(result.Issues, issue => issue.Message.Contains("Unknown target state"));
        Assert.Equal(4, issue.Line);
        Assert.Equal(12, issue.Column);
    }

    [Fact]
    public void Reports_missing_machine_closing_brace()
    {
        var result = new FsmParser().Parse("fsm Broken {\n  [*] --> Idle\n  state Idle\n\n\n");

        Assert.False(result.Success);
        var issue = Assert.Single(result.Issues, issue => issue.Message.Contains("Machine 'Broken' is missing a closing '}'"));
        Assert.Equal(3, issue.Line);
        Assert.Equal(3, issue.Column);
    }

    [Fact]
    public void Reports_trailing_content_after_machine()
    {
        var result = new FsmParser().Parse("""
            fsm Broken {
              [*] --> Idle
              state Idle
            }
            this should not be ignored
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Issues, issue => issue.Line == 5 && issue.Message.Contains("Unexpected content after"));
    }

    [Fact]
    public void Reports_content_before_machine_header()
    {
        var result = new FsmParser().Parse("""
            junk before header
            fsm Valid {
              [*] --> Idle
              state Idle
            }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Issues, issue =>
            issue.Line == 1 && issue.Message.Contains("Unexpected content before the machine header"));
    }

    [Fact]
    public void Allows_comments_before_machine_header()
    {
        var result = new FsmParser().Parse("""
            // generated by hand
            fsm Valid {
              [*] --> Idle
              state Idle
            }
            """);

        Assert.True(result.Success, string.Join("; ", result.Issues));
    }

    [Fact]
    public void Reports_unrecognised_statement_with_line_number()
    {
        var result = new FsmParser().Parse("""
            fsm Broken {
              [*] --> Idle
              state Idle
              nonsense here
            }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Issues, issue => issue.Line == 4 && issue.Message == "Unrecognised statement.");
    }
}
