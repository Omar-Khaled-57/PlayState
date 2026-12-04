using System.Windows.Input;
using PlayState.App.Infrastructure;
using PlayState.Core.Security;

namespace PlayState.App.ViewModels;

/// <summary>
/// Legacy standalone sign-in view model (not used by `MainViewModel`, which
/// uses unified `AuthViewModel`). Kept compiled + `DataTemplate`-registered.
/// Verifies username + password locally on `Task.Run`; raises `Authenticated`.
/// </summary>
public sealed class LoginViewModel : ViewModelBase
{
    private readonly LocalAuthService _auth;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isBusy;

    public LoginViewModel(LocalAuthService auth)
    {
        _auth = auth;
        LoginCommand = new AsyncRelayCommand(_ => LoginAsync());
    }

    public event EventHandler? Authenticated;

    public string Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public ICommand LoginCommand { get; }

    private async Task LoginAsync()
    {
        IsBusy = true;
        ErrorMessage = string.Empty;

        var username = Username;
        var password = Password;
        var account = await Task.Run(() => _auth.Login(username, password));

        if (account is null)
        {
            ErrorMessage = "Incorrect username or password.";
            Password = string.Empty;
        }
        else
        {
            Password = string.Empty;
            Authenticated?.Invoke(this, EventArgs.Empty);
        }

        IsBusy = false;
    }
}

/// <summary>
/// Legacy standalone account-creation view model (not used by `MainViewModel`,
/// which uses unified `AuthViewModel`). Kept compiled + `DataTemplate`-registered.
/// Creates a local account on `Task.Run`; password ≥ 8 + confirm; raises `AccountCreated`.
/// </summary>
public sealed class CreateAccountViewModel : ViewModelBase
{
    private readonly LocalAuthService _auth;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _confirmPassword = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isBusy;

    public CreateAccountViewModel(LocalAuthService auth)
    {
        _auth = auth;
        CreateCommand = new AsyncRelayCommand(_ => CreateAsync());
    }

    public event EventHandler? AccountCreated;

    public string Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        set => SetProperty(ref _confirmPassword, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public ICommand CreateCommand { get; }

    private async Task CreateAsync()
    {
        ErrorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(Username))
        {
            ErrorMessage = "Choose a username.";
            return;
        }

        if (Password.Length < 8)
        {
            ErrorMessage = "Use at least 8 characters.";
            return;
        }

        if (!string.Equals(Password, ConfirmPassword, StringComparison.Ordinal))
        {
            ErrorMessage = "The passwords do not match.";
            return;
        }

        IsBusy = true;
        var username = Username.Trim();
        var password = Password;

        try
        {
            await Task.Run(() => _auth.CreateAccount(username, password));
            Password = string.Empty;
            ConfirmPassword = string.Empty;
            AccountCreated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
