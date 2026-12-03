using PlayState.App.Infrastructure;
using PlayState.Core.Models;
using PlayState.Core.Security;
using PlayState.Core.Storage;

namespace PlayState.App.ViewModels;

/// <summary>
/// v1 opens straight into the workspace. Auth view models remain in the
/// codebase, but the gate itself is deferred to the final increment.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private object _currentView = null!;
    private WorkspaceViewModel? _workspace;

    public MainViewModel()
    {
        OpenWorkspace();
    }

    public object CurrentView
    {
        get => _currentView;
        private set => SetProperty(ref _currentView, value);
    }

    public WorkspaceViewModel? Workspace
    {
        get => _workspace;
        private set => SetProperty(ref _workspace, value);
    }

    private void OpenWorkspace()
    {
        var auth = new LocalAuthService();
        JsonFileStore.TryRead<LocalAccount>(auth.AccountFile, out var account, out _);
        var workspace = new WorkspaceViewModel(auth, account?.Username ?? "Player");

        workspace.RequestedLogout += (_, _) =>
        {
            // Sign-in is deferred; the event remains wired for the final increment.
        };
        workspace.LocalDataReset += (_, _) => OpenWorkspace();

        Workspace = workspace;
        ThemeManager.Apply(workspace.Theme);
        CurrentView = workspace;
    }
}
