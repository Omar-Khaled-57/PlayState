using System.IO;
using System.Windows.Input;
using System.Windows.Media;

using PlayState.App.Infrastructure;
using PlayState.Core.Models;
using PlayState.Core.Security;
using PlayState.Core.Storage;

namespace PlayState.App.ViewModels;

/// <summary>
/// Profile + settings modal content. Editable fields: username, email,
/// profile picture, team name + role. Password is never shown; it can be
/// changed after verifying the current one. Sign-out is offered here.
/// </summary>
public sealed class ProfileViewModel : ViewModelBase
{
    private readonly LocalAuthService _auth;

    private string _username = string.Empty;
    private string _email = string.Empty;
    private bool _hasTeam;
    private string _teamName = string.Empty;
    private string _teamRole = string.Empty;

    private string _pfpPath = string.Empty;
    private ImageSource? _pfpSource;
    private string _pfpInitial = "?";

    private string _currentPassword = string.Empty;
    private string _newPassword = string.Empty;
    private string _confirmPassword = string.Empty;
    private string _passwordMessage = string.Empty;
    private bool _passwordMessageIsError;

    private string _errorMessage = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isBusy;

    public ProfileViewModel(LocalAuthService auth)
    {
        _auth = auth;

        SaveCommand = new AsyncRelayCommand(_ => SaveAsync());
        ChoosePfpCommand = new RelayCommand(_ => ChoosePfp());
        ClearPfpCommand = new AsyncRelayCommand(_ => ClearPfpAsync());
        ChangePasswordCommand = new AsyncRelayCommand(_ => ChangePasswordAsync());
        SignOutCommand = new RelayCommand(_ => SignOutRequested?.Invoke(this, EventArgs.Empty));
        CloseCommand = new RelayCommand(_ => RequestClose?.Invoke(this, EventArgs.Empty));

        Load();
    }

    /// <summary>Raised after any persisted change so the shell can refresh.</summary>
    public event EventHandler? ProfileChanged;

    /// <summary>Raised when the user asks to sign out.</summary>
    public event EventHandler? SignOutRequested;

    /// <summary>Raised when the dialog should close.</summary>
    public event EventHandler? RequestClose;

    /// <summary>Raised after the password changes so the view can clear password boxes.</summary>
    public event EventHandler? PasswordChanged;

    public string Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    public string Email
    {
        get => _email;
        set => SetProperty(ref _email, value);
    }

    public bool HasTeam
    {
        get => _hasTeam;
        set => SetProperty(ref _hasTeam, value);
    }

    public string TeamName
    {
        get => _teamName;
        set => SetProperty(ref _teamName, value);
    }

    public string TeamRole
    {
        get => _teamRole;
        set => SetProperty(ref _teamRole, value);
    }

    public string PfpPath
    {
        get => _pfpPath;
        private set
        {
            if (SetProperty(ref _pfpPath, value))
            {
                OnPropertyChanged(nameof(HasPfp));
            }
        }
    }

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

    public bool HasPfp => _pfpSource is not null || !string.IsNullOrWhiteSpace(_pfpPath);

    public string PfpInitial
    {
        get => _pfpInitial;
        private set => SetProperty(ref _pfpInitial, value);
    }

    // ---- password change ----

    public string CurrentPassword
    {
        get => _currentPassword;
        set => SetProperty(ref _currentPassword, value);
    }

    public string NewPassword
    {
        get => _newPassword;
        set => SetProperty(ref _newPassword, value);
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        set => SetProperty(ref _confirmPassword, value);
    }

    public string PasswordMessage
    {
        get => _passwordMessage;
        private set => SetProperty(ref _passwordMessage, value);
    }

    public bool PasswordMessageIsError
    {
        get => _passwordMessageIsError;
        private set => SetProperty(ref _passwordMessageIsError, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public ICommand SaveCommand { get; }
    public ICommand ChoosePfpCommand { get; }
    public ICommand ClearPfpCommand { get; }
    public ICommand ChangePasswordCommand { get; }
    public ICommand SignOutCommand { get; }
    public ICommand CloseCommand { get; }

    private void Load()
    {
        var account = _auth.GetCurrentAccount();
        if (account is null)
        {
            return;
        }

        _username = account.Username;
        _email = account.Email;
        _hasTeam = account.HasTeam;
        _teamName = account.TeamName;
        _teamRole = account.TeamRole;
        _pfpPath = account.Pfp;

        OnPropertyChanged(string.Empty);
        ReloadPfp(account);
    }

    private void ReloadPfp(LocalAccount account)
    {
        PfpInitial = account.PfpInitial;
        PfpSource = account.HasPfp ? PfpImageLoader.Load(account.Pfp) : null;
        PfpPath = account.Pfp;
        OnPropertyChanged(nameof(HasPfp));
    }

    private async Task SaveAsync()
    {
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;

        var username = Username.Trim();
        var email = Email.Trim();
        var teamName = HasTeam ? TeamName.Trim() : string.Empty;
        var teamRole = HasTeam ? TeamRole.Trim() : string.Empty;

        if (username.Length == 0)
        {
            ErrorMessage = "A username is required.";
            return;
        }

        if (email.Length == 0)
        {
            ErrorMessage = "Enter your email address.";
            return;
        }

        if (!LocalAuthService.IsValidEmail(email))
        {
            ErrorMessage = "Enter a valid email address.";
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => _auth.UpdateProfile(username, email, teamName, teamRole));
            Username = username;
            Email = email;
            TeamName = teamName;
            TeamRole = teamRole;
            PfpInitial = string.IsNullOrWhiteSpace(username) ? "?" : username[0].ToString().ToUpperInvariant();
            StatusMessage = "Profile saved.";
            ProfileChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ChoosePfp()
    {
        // Pick a local image, then prompt a 1:1 circular cropper to align it.
        string? cropped;
        try
        {
            cropped = PfpPicker.PickAndCrop();
        }
        catch (ArgumentException exception)
        {
            ErrorMessage = exception.Message;
            return;
        }

        if (cropped is null)
        {
            return; // cancelled
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;

        try
        {
            var account = _auth.SetProfilePicture(cropped);
            ReloadPfp(account);
            StatusMessage = "Profile picture updated.";
            ProfileChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            TryDeleteTemp(cropped);
        }
    }

    private async Task ClearPfpAsync()
    {
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;
        try
        {
            var account = await Task.Run(_auth.ClearProfilePicture);
            ReloadPfp(account);
            StatusMessage = "Profile picture removed.";
            ProfileChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ChangePasswordAsync()
    {
        PasswordMessage = string.Empty;
        PasswordMessageIsError = false;

        if (CurrentPassword.Length == 0)
        {
            SetPasswordMessage("Enter your current password.", isError: true);
            return;
        }

        if (NewPassword.Length < 8)
        {
            SetPasswordMessage("Use a new password of at least 8 characters.", isError: true);
            return;
        }

        if (!string.Equals(NewPassword, ConfirmPassword, StringComparison.Ordinal))
        {
            SetPasswordMessage("The new passwords do not match.", isError: true);
            return;
        }

        IsBusy = true;
        try
        {
            var current = CurrentPassword;
            var replacement = NewPassword;
            var changed = await Task.Run(() => _auth.ChangePassword(current, replacement));

            if (!changed)
            {
                SetPasswordMessage("Current password is incorrect.", isError: true);
                return;
            }

            CurrentPassword = string.Empty;
            NewPassword = string.Empty;
            ConfirmPassword = string.Empty;
            SetPasswordMessage("Password updated.", isError: false);
            PasswordChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            SetPasswordMessage(exception.Message, isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SetPasswordMessage(string message, bool isError)
    {
        PasswordMessage = message;
        PasswordMessageIsError = isError;
    }

    private static void TryDeleteTemp(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort: a stray temp file is harmless.
        }
    }
}

