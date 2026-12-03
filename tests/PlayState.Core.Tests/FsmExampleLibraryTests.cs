using System.Text.Json;
using PlayState.Core.Examples;
using PlayState.Core.Models;
using PlayState.Core.Parsing;
using PlayState.Core.Storage;

namespace PlayState.Core.Tests;

public sealed class FsmExampleLibraryTests
{
    [Fact]
    public void Every_example_parses_and_has_a_unique_matching_name()
    {
        var examples = FsmExampleLibrary.All;
        var parser = new FsmParser();

        Assert.NotEmpty(examples);
        Assert.Equal(examples.Count, examples.Select(example => example.Name).Distinct(StringComparer.Ordinal).Count());

        foreach (var example in examples)
        {
            var result = parser.Parse(example.Source);
            var machine = FsmExampleLibrary.CreateMachine(example);

            Assert.True(result.Success, $"{example.Name}: {string.Join("; ", result.Issues)}");
            Assert.Equal(example.Name, result.Definition!.Name);
            Assert.Equal(result.Definition.States.Count, machine.StateColors.Count);
            Assert.All(result.Definition.States, state =>
                Assert.True(machine.StateColors.ContainsKey(state.Name), $"{example.Name} is missing a color for {state.Name}"));
        }
    }

    [Fact]
    public void Includes_requested_account_flow_examples()
    {
        var names = FsmExampleLibrary.All.Select(example => example.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("Login", names);
        Assert.Contains("SignUp", names);
        Assert.Contains("AdminSignIn", names);
        Assert.Contains("PasswordReset", names);
        Assert.Contains("TwoFactorSignIn", names);
    }

    [Fact]
    public void Workspace_seeds_examples_once_without_replacing_existing_machines()
    {
        var workspace = new WorkspaceState();
        var customLogin = new FsmDocument { Name = "Login", Source = "custom login source" };
        workspace.Machines.Add(customLogin);

        workspace.SeedBuiltInExamplesOnce();
        var seededCount = workspace.Machines.Count;
        workspace.SeedBuiltInExamplesOnce();

        Assert.True(workspace.BuiltInExamplesAdded);
        Assert.Equal(seededCount, workspace.Machines.Count);
        Assert.Same(customLogin, workspace.Machines.Single(machine => machine.Name == "Login"));
        Assert.Contains(workspace.Machines, machine => machine.Name == "SignUp");
        Assert.Contains(workspace.Machines, machine => machine.Name == "AdminSignIn");
    }

    [Fact]
    public void Workspace_adds_missing_colors_to_an_existing_unmodified_example()
    {
        var example = FsmExampleLibrary.All.Single(item => item.Name == "Login");
        var existing = new FsmDocument { Name = example.Name, Source = example.Source };
        existing.StateColors["NotSignedIn"] = "#123456";
        var workspace = new WorkspaceState();
        workspace.Machines.Add(existing);
        workspace.BuiltInExamplesAdded = true;

        workspace.SeedBuiltInExamplesOnce();

        Assert.Equal("#123456", existing.StateColors["NotSignedIn"]);
        Assert.Equal(9, existing.StateColors.Count);
    }

    [Fact]
    public void Deleting_a_generated_example_route_does_not_restore_it_on_normalize()
    {
        var workspace = new WorkspaceState();
        workspace.SeedBuiltInExamplesOnce();
        var machine = workspace.Machines.Single(item => item.Name == "Login");
        var route = machine.SavedEventCycles.First(item => item.Key.StartsWith("Route ", StringComparison.Ordinal));

        machine.SavedEventCycles.Remove(route.Key);
        workspace.Normalize();

        Assert.False(machine.SavedEventCycles.ContainsKey(route.Key));
        Assert.True(machine.ExampleEventRoutesSeeded);
    }

    [Fact]
    public void Seed_marker_survives_workspace_round_trip_and_old_files_default_to_unseeded()
    {
        var workspace = new WorkspaceState();
        workspace.SeedBuiltInExamplesOnce();
        var restored = JsonSerializer.Deserialize<WorkspaceState>(JsonSerializer.Serialize(workspace))!;
        var seededCount = restored.Machines.Count;

        restored.SeedBuiltInExamplesOnce();

        Assert.True(restored.BuiltInExamplesAdded);
        Assert.Equal(seededCount, restored.Machines.Count);
        Assert.All(restored.Machines.Where(machine =>
                FsmExampleLibrary.All.Any(example =>
                    example.Name.Equals(machine.Name, StringComparison.Ordinal) &&
                    example.Source.Equals(machine.Source, StringComparison.Ordinal))),
            machine => Assert.True(machine.ExampleEventRoutesSeeded));

        var oldWorkspace = JsonSerializer.Deserialize<WorkspaceState>(
            """{"SchemaVersion":1,"Machines":[],"Settings":{}}""");
        Assert.NotNull(oldWorkspace);
        Assert.False(oldWorkspace.BuiltInExamplesAdded);
    }
}
