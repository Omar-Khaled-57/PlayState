using System.Windows;
using PlayState.App.ViewModels;

namespace PlayState.App.Views;

/// <summary>Shared entry points for the graphical state editor.</summary>
public static class StateDialogs
{
    public static void Add(Window? owner, WorkspaceViewModel workspace)
    {
        if (workspace.SelectedMachine is null)
        {
            ShowError(owner, "Select a machine before adding a state.");
            return;
        }

        var existing = workspace.Definition?.States.Select(state => state.Name).ToArray()
                       ?? Array.Empty<string>();
        var dialog = new StateEditorWindow(null, false, null, existing);
        if (!Show(dialog, owner) || dialog.Result is null)
        {
            return;
        }

        var error = workspace.AddState(dialog.Result.Edit, dialog.Result.Color);
        if (error is not null)
        {
            ShowError(owner, error);
        }
    }

    public static void Edit(Window? owner, WorkspaceViewModel workspace, string stateName)
    {
        var definition = workspace.Definition;
        var state = definition?.States.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, stateName, StringComparison.Ordinal));

        if (definition is null || state is null)
        {
            ShowError(owner, "The state is not available in the current graph.");
            return;
        }

        var isInitial = string.Equals(definition.InitialState, stateName, StringComparison.Ordinal);
        var existing = definition.States
            .Where(candidate => !string.Equals(candidate.Name, stateName, StringComparison.Ordinal))
            .Select(candidate => candidate.Name)
            .ToArray();

        var transitions = definition.Transitions
            .Where(transition =>
                string.Equals(transition.From, stateName, StringComparison.Ordinal) ||
                string.Equals(transition.To, stateName, StringComparison.Ordinal))
            .Select(transition => new PlayState.Core.Editing.StateTransitionEdit
            {
                Other = string.Equals(transition.From, stateName, StringComparison.Ordinal)
                    ? transition.To
                    : transition.From,
                Incoming = string.Equals(transition.To, stateName, StringComparison.Ordinal),
                Event = transition.Event,
                Guard = transition.Guard,
                Action = transition.Action
            })
            .ToArray();

        var dialog = new StateEditorWindow(state, isInitial, workspace.GetStateColor(stateName), existing, transitions);
        if (!Show(dialog, owner) || dialog.Result is null)
        {
            return;
        }

        var error = workspace.UpdateState(stateName, dialog.Result.Edit, dialog.Result.Color);
        if (error is not null)
        {
            ShowError(owner, error);
        }
    }

    public static void Delete(Window? owner, WorkspaceViewModel workspace, string stateName)
    {
        var answer = owner is null
            ? MessageBox.Show(
                $"Delete state '{stateName}'? Its transitions will be removed too.",
                "PlayState",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning)
            : MessageBox.Show(
                owner,
                $"Delete state '{stateName}'? Its transitions will be removed too.",
                "PlayState",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        var error = workspace.DeleteState(stateName);
        if (error is not null)
        {
            ShowError(owner, error);
        }
    }

    private static bool Show(StateEditorWindow dialog, Window? owner)
    {
        if (owner is not null)
        {
            dialog.Owner = owner;
        }

        return dialog.ShowDialog() == true;
    }

    private static void ShowError(Window? owner, string message)
    {
        if (owner is null)
        {
            MessageBox.Show(message, "PlayState", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(owner, message, "PlayState", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
