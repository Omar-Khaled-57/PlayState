using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PlayState.App.Infrastructure;
using PlayState.Core.Security;
using PlayState.Core.Storage;

namespace PlayState.App.ViewModels;

/// <summary>Which face of the auth page is showing.</summary>
public enum AuthMode
{
    /// <summary>Create a local account. The first-run default.</summary>
    SignUp,

    /// <summary>Sign in to an existing local account.</summary>
    SignIn
}

/// <summary>
/// Unified sign-in / sign-up page. First launch starts in
/// <see cref="AuthMode.SignUp"/>; a returning account starts in
/// <see cref="AuthMode.SignIn"/>. All validation happens locally.
/// </summary>
public sealed class AuthViewModel : ViewModelBase
{
    private readonly LocalAuthService _auth;

    private AuthMode _mode;
    private string _errorMessage = string.Empty;
    private bool _isBusy;

    // Sign-up
    private string _signUpUsername = string.Empty;
    private string _signUpEmail = string.Empty;
    private string _signUpPassword = string.Empty;
    private string _signUpConfirmPassword = string.Empty;
    private string _signUpPfpSource = string.Empty;
    private ImageSource? _signUpPfpPreview;
    private string _signUpTeamName = string.Empty;
    private string _signUpTeamRole = string.Empty;
    private bool _signUpHasTeam;

    // Sign-in
    private string _signInIdentifier = string.Empty;
    private string _signInPassword = string.Empty;

    public AuthViewModel(LocalAuthService auth, AuthMode mode = AuthMode.SignUp)
    {
        _auth = auth;
        _mode = mode;

        SubmitCommand = new AsyncRelayCommand(_ => SubmitAsync());
        ToggleModeCommand = new RelayCommand(_ => ToggleMode());
        ChooseSignUpPfpCommand = new RelayCommand(_ => ChooseSignUpPfp());
        ClearSignUpPfpCommand = new RelayCommand(_ => ClearSignUpPfp());
    }

    /// <summary>Raised after a successful sign-up or sign-in.</summary>
    public event EventHandler? Authenticated;

    public AuthMode Mode
    {
        get => _mode;
        private set
        {
            if (SetProperty(ref _mode, value))
            {
                OnPropertyChanged(nameof(IsSignUp));
                OnPropertyChanged(nameof(IsSignIn));
                OnPropertyChanged(nameof(Heading));
                OnPropertyChanged(nameof(Subtitle));
                OnPropertyChanged(nameof(SubmitLabel));
                OnPropertyChanged(nameof(TogglePrompt));
                OnPropertyChanged(nameof(ToggleLinkLabel));
            }
        }
    }

    public bool IsSignUp => _mode == AuthMode.SignUp;
    public bool IsSignIn => _mode == AuthMode.SignIn;

    public string Heading => IsSignUp ? "Create your account" : "Welcome back";
    public string Subtitle => IsSignUp
        ? "One local account. Everything stays on this device."
        : "Sign in to your local PlayState studio.";
    public string SubmitLabel => IsSignUp ? "Create account" : "Sign in";
    public string TogglePrompt => IsSignUp ? "Already have an account?" : "New here?";
    public string ToggleLinkLabel => IsSignUp ? "Sign in" : "Create an account";

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    // ---- Sign-up ----

    public string SignUpUsername
    {
        get => _signUpUsername;
        set
        {
            if (SetProperty(ref _signUpUsername, value))
            {
                OnPropertyChanged(nameof(SignUpPfpInitial));
            }
        }
    }

    public string SignUpEmail
    {
        get => _signUpEmail;
        set => SetProperty(ref _signUpEmail, value);
    }

    public string SignUpPassword
    {
        get => _signUpPassword;
        set => SetProperty(ref _signUpPassword, value);
    }

    public string SignUpConfirmPassword
    {
        get => _signUpConfirmPassword;
        set => SetProperty(ref _signUpConfirmPassword, value);
    }

    public string SignUpPfpSource
    {
        get => _signUpPfpSource;
        private set
        {
            if (SetProperty(ref _signUpPfpSource, value))
            {
                OnPropertyChanged(nameof(SignUpPfpInitial));
                OnPropertyChanged(nameof(HasSignUpPfp));
            }
        }
    }

    public ImageSource? SignUpPfpPreview
    {
        get => _signUpPfpPreview;
        private set
        {
            if (SetProperty(ref _signUpPfpPreview, value))
            {
                OnPropertyChanged(nameof(HasSignUpPfp));
            }
        }
    }

    public bool HasSignUpPfp => _signUpPfpPreview is not null || !string.IsNullOrWhiteSpace(_signUpPfpSource);

    public string SignUpPfpInitial =>
        string.IsNullOrWhiteSpace(_signUpUsername) ? "?" : _signUpUsername.Trim()[0].ToString().ToUpperInvariant();

    public string SignUpTeamName
    {
        get => _signUpTeamName;
        set => SetProperty(ref _signUpTeamName, value);
    }

    public string SignUpTeamRole
    {
        get => _signUpTeamRole;
        set => SetProperty(ref _signUpTeamRole, value);
    }

    public bool SignUpHasTeam
    {
        get => _signUpHasTeam;
        set => SetProperty(ref _signUpHasTeam, value);
    }

    // ---- Sign-in ----

    public string SignInIdentifier
    {
        get => _signInIdentifier;
        set => SetProperty(ref _signInIdentifier, value);
    }

    public string SignInPassword
    {
        get => _signInPassword;
        set => SetProperty(ref _signInPassword, value);
    }

    public ICommand SubmitCommand { get; }
    public ICommand ToggleModeCommand { get; }
    public ICommand ChooseSignUpPfpCommand { get; }
    public ICommand ClearSignUpPfpCommand { get; }

    private void ToggleMode()
    {
        ErrorMessage = string.Empty;
        Mode = IsSignUp ? AuthMode.SignIn : AuthMode.SignUp;
    }

    private void ChooseSignUpPfp()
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
        // The cropper already produced a valid 1:1 PNG; set it for sign-up
        // regardless, and show a preview when it can be rendered.
        SignUpPfpSource = cropped;
        SignUpPfpPreview = PfpImageLoader.Load(cropped);
    }

    private void ClearSignUpPfp()
    {
        SignUpPfpSource = string.Empty;
        SignUpPfpPreview = null;
    }

    private async Task SubmitAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            if (IsSignUp)
            {
                await SubmitSignUpAsync();
            }
            else
            {
                await SubmitSignInAsync();
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SubmitSignUpAsync()
    {
        var username = SignUpUsername.Trim();
        var email = SignUpEmail.Trim();
        var password = SignUpPassword;
        var pfpSource = SignUpPfpSource;
        var hasTeam = SignUpHasTeam;
        var teamName = hasTeam ? SignUpTeamName.Trim() : string.Empty;
        var teamRole = hasTeam ? SignUpTeamRole.Trim() : string.Empty;

        if (username.Length == 0)
        {
            ErrorMessage = "Choose a username.";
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

        if (password.Length < 8)
        {
            ErrorMessage = "Use a password of at least 8 characters.";
            return;
        }

        if (!string.Equals(password, SignUpConfirmPassword, StringComparison.Ordinal))
        {
            ErrorMessage = "The passwords do not match.";
            return;
        }

        try
        {
            await Task.Run(() => _auth.CreateAccount(username, password, email, pfpSource, teamName, teamRole));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException)
        {
            ErrorMessage = exception.Message;
            return;
        }

        // Clear secrets on success; never keep them in memory longer than needed.
        SignUpPassword = string.Empty;
        SignUpConfirmPassword = string.Empty;
        Authenticated?.Invoke(this, EventArgs.Empty);
    }

    private async Task SubmitSignInAsync()
    {
        var identifier = SignInIdentifier.Trim();
        var password = SignInPassword;

        if (identifier.Length == 0 || password.Length == 0)
        {
            ErrorMessage = "Enter your username or email and password.";
            return;
        }

        PlayState.Core.Models.LocalAccount? account;
        try
        {
            account = await Task.Run(() => _auth.Login(identifier, password));
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or InvalidOperationException)
        {
            ErrorMessage = "We couldn't read your local account. Please try again.";
            return;
        }

        if (account is null)
        {
            ErrorMessage = "Incorrect username/email or password.";
            SignInPassword = string.Empty;
            return;
        }

        SignInPassword = string.Empty;
        Authenticated?.Invoke(this, EventArgs.Empty);
    }
}

