using System.Windows.Media;
using PlayState.App.Infrastructure;
using PlayState.Core.Models;
using PlayState.Core.Security;
using PlayState.Core.Storage;

namespace PlayState.App.ViewModels;

/// <summary>
/// Application shell. Gates the workspace behind a local account:
/// first launch (no account) shows sign-up; a returning account shows
/// sign-in; an already signed-in account opens straight to the workspace.
/// Signed-in state persists until an explicit sign-out or data reset.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private readonly LocalAuthService _auth;
    private object _currentView = null!;
    private WorkspaceViewModel? _workspace;

    private string _displayName = "Player";
    private ImageSource? _pfpSource;
    private string _pfpInitial = "?";

    public MainViewModel()
    {
        _auth = new LocalAuthService();
        StoragePaths.EnsureDirectory();

        var account = _auth.GetCurrentAccount();
        if (account is null)
        {
            // First time opening: start in the sign-up state.
            ShowAuth(AuthMode.SignUp);
        }
        else if (account.IsSignedIn)
        {
            // A previously signed-in user stays signed in until signed out.
            OpenWorkspace(account);
        }
        else
        {
            ShowAuth(AuthMode.SignIn);
        }
    }

    public LocalAuthService Auth => _auth;

    public object CurrentView
    {
        get => _currentView;
        private set => SetProperty(ref _currentView, value);
    }

    public WorkspaceViewModel? Workspace
    {
        get => _workspace;
        private set
        {
            if (SetProperty(ref _workspace, value))
            {
                OnPropertyChanged(nameof(IsSignedIn));
            }
        }
    }

    public bool IsSignedIn => _workspace is not null;

    /// <summary>Display name for the title bar; refreshed from the account.</summary>
    public string DisplayName
    {
        get => _displayName;
        private set => SetProperty(ref _displayName, value);
    }

    /// <summary>Profile picture source for the top-corner avatar; null renders initials.</summary>
    public ImageSource? PfpSource
    {
        get => _pfpSource;
        private set
        {
            if (SetProperty(ref _pfpSource, value))
            {
                OnPropertyChanged(nameof(HasPfp));
            }
        }
    }

    public string PfpInitial
    {
        get => _pfpInitial;
        private set => SetProperty(ref _pfpInitial, value);
    }

    public bool HasPfp => _pfpSource is not null;

    /// <summary>Shows the auth page (sign-up or sign-in) and drops any open workspace reference.</summary>
    public void ShowAuth(AuthMode mode)
    {
        // Dropping the only workspace reference is what releases its autosave
        // and simulator timers; there is no separate dispose path.
        Workspace = null;
        OnPropertyChanged(nameof(IsSignedIn));

        var authViewModel = new AuthViewModel(_auth, mode);
        authViewModel.Authenticated += (_, _) =>
        {
            var account = _auth.GetCurrentAccount();
            if (account is not null)
            {
                OpenWorkspace(account);
            }
        };

        CurrentView = authViewModel;
        RefreshAccount();
    }

    /// <summary>Signs out: flush workspace, clear persisted session, return to sign-in.</summary>
    /// <remarks>Flush edits and shut down the simulator before clearing the persisted
    /// session so a failed flush cannot discard edits while appearing signed out.</remarks>
    public void SignOut()
    {
        var workspace = Workspace;
        if (workspace is not null)
        {
            // Never silently discard pending edits on the way out.
            if (!workspace.FlushPendingSave())
            {
                return;
            }

            workspace.Simulator.Shutdown();
        }

        _auth.SignOut();
        Workspace = null;
        ShowAuth(AuthMode.SignIn);
    }

    /// <summary>Re-reads account state for the title-bar avatar / name and workspace username.</summary>
    public void RefreshAccount()
    {
        var account = _auth.GetCurrentAccount();

        DisplayName = account?.Username ?? "Player";
        PfpSource = account is not null ? PfpImageLoader.Load(account.Pfp) : null;
        PfpInitial = account?.PfpInitial ?? "?";

        if (Workspace is not null && account is not null)
        {
            Workspace.SetUsername(account.Username);
        }
    }

    private void OpenWorkspace(LocalAccount account)
    {
        var workspace = new WorkspaceViewModel(_auth, account.Username);

        workspace.RequestedLogout += (_, _) => SignOut();

        workspace.LocalDataReset += (_, _) =>
        {
            // Reset already removed the account + workspace files and shut
            // down the simulator; route to first-run sign-up.
            Workspace = null;
            ShowAuth(AuthMode.SignUp);
        };

        Workspace = workspace;
        ThemeManager.Apply(workspace.Theme);
        CurrentView = workspace;
        RefreshAccount();
    }
}
