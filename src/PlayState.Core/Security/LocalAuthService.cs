using PlayState.Core.Models;
using PlayState.Core.Storage;

namespace PlayState.Core.Security;

/// <summary>
/// Local-only account gate. No server, no session token, no recovery path —
/// data reset is an explicit destructive action in the app settings.
/// </summary>
public sealed class LocalAuthService
{
    private readonly string _accountFile;

    public LocalAuthService(string? accountFile = null)
    {
        _accountFile = accountFile ?? StoragePaths.AccountFile;
    }

    public string AccountFile => _accountFile;

    public bool HasAccount => File.Exists(_accountFile);

    public LocalAccount CreateAccount(string username, string password)
    {
        if (HasAccount)
        {
            throw new InvalidOperationException("A local account already exists.");
        }

        var name = username?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw new ArgumentException("A username is required.", nameof(username));
        }

        if (string.IsNullOrEmpty(password) || password.Length < 8)
        {
            throw new ArgumentException("Password must be at least 8 characters.", nameof(password));
        }

        var account = new LocalAccount
        {
            Username = name,
            PasswordHash = ScryptPasswordHasher.Hash(password)
        };

        JsonFileStore.WriteAtomic(_accountFile, account);
        return account;
    }

    public LocalAccount? Login(string username, string password)
    {
        var account = JsonFileStore.Read<LocalAccount>(_accountFile);
        if (account is null)
        {
            return null;
        }

        if (!string.Equals(account.Username, username?.Trim(), StringComparison.Ordinal))
        {
            return null;
        }

        return ScryptPasswordHasher.Verify(password, account.PasswordHash) ? account : null;
    }
}
