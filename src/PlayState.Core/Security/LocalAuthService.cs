using System.Text.RegularExpressions;
using PlayState.Core.Models;
using PlayState.Core.Storage;

namespace PlayState.Core.Security;

/// <summary>
/// Local-only account gate. No server, no session token, no recovery path —
/// data reset is an explicit destructive action in the app settings.
/// A persisted <see cref="LocalAccount.IsSignedIn"/> flag keeps the user
/// signed in across launches until <see cref="SignOut"/> or a data reset.
/// </summary>
public sealed class LocalAuthService
{
    private static readonly Regex EmailPattern = new(
        @"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly string _accountFile;
    private readonly string _pfpDirectory;

    public LocalAuthService(string? accountFile = null)
    {
        _accountFile = accountFile ?? StoragePaths.AccountFile;
        _pfpDirectory = PfpStorage.PfpDirectoryFor(_accountFile);
    }

    public string AccountFile => _accountFile;

    public bool HasAccount => File.Exists(_accountFile);

    /// <summary>True when an account exists and its persisted session flag is set.</summary>
    public bool IsSignedIn => GetCurrentAccount()?.IsSignedIn == true;

    /// <summary>
    /// Simple, conservative email check. Empty is invalid; callers decide
    /// whether email is required.
    /// </summary>
    public static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && EmailPattern.IsMatch(email.Trim());

    /// <summary>Reads the current account, or null when none exists / it cannot be parsed.</summary>
    public LocalAccount? GetCurrentAccount()
    {
        if (!File.Exists(_accountFile))
        {
            return null;
        }

        try
        {
            // Read the primary file only: a backup left beside it must never
            // resurrect a signed-out or deleted account.
            return JsonFileStore.Read<LocalAccount>(_accountFile);
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Legacy two-argument creation; no email, picture, or team.</summary>
    public LocalAccount CreateAccount(string username, string password) =>
        CreateAccount(username, password, email: string.Empty, pfpSourcePath: null, teamName: null, teamRole: null);

    /// <summary>
    /// Creates the single local account and signs it in. <paramref name="pfpSourcePath"/>,
    /// when set, is copied into app data; see <see cref="PfpStorage.Import"/>.
    /// </summary>
    public LocalAccount CreateAccount(
        string username,
        string password,
        string email,
        string? pfpSourcePath,
        string? teamName,
        string? teamRole)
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

        var trimmedEmail = email?.Trim() ?? string.Empty;
        if (trimmedEmail.Length > 0 && !IsValidEmail(trimmedEmail))
        {
            throw new ArgumentException("Enter a valid email address.", nameof(email));
        }

        var team = teamName?.Trim() ?? string.Empty;
        var role = teamRole?.Trim() ?? string.Empty;

        var account = new LocalAccount
        {
            SchemaVersion = LocalAccount.CurrentSchemaVersion,
            Username = name,
            Email = trimmedEmail,
            PasswordHash = ScryptPasswordHasher.Hash(password),
            TeamName = team,
            TeamRole = team.Length == 0 ? string.Empty : role,
            IsSignedIn = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        if (!string.IsNullOrWhiteSpace(pfpSourcePath))
        {
            account.Pfp = PfpStorage.Import(pfpSourcePath!, _pfpDirectory);
        }

        JsonFileStore.WriteAtomic(_accountFile, account);
        return account;
    }

    /// <summary>
    /// Verifies a username-or-email + password pair. On success the account's
    /// persisted session flag is set and returned; on failure null. The
    /// identifier match on username is exact; email match is case-insensitive.
    /// </summary>
    public LocalAccount? Login(string username, string password)
    {
        var account = GetCurrentAccount();
        if (account is null)
        {
            return null;
        }

        var identifier = username?.Trim() ?? string.Empty;
        if (identifier.Length == 0)
        {
            return null;
        }

        var nameMatches = string.Equals(account.Username, identifier, StringComparison.Ordinal);
        var emailMatches = account.Email.Length > 0 &&
                           string.Equals(account.Email, identifier, StringComparison.OrdinalIgnoreCase);

        if (!nameMatches && !emailMatches)
        {
            return null;
        }

        if (!ScryptPasswordHasher.Verify(password, account.PasswordHash))
        {
            return null;
        }

        account.IsSignedIn = true;
        account.UpdatedAt = DateTimeOffset.UtcNow;
        JsonFileStore.WriteAtomic(_accountFile, account);
        return account;
    }

    /// <summary>Clears the persisted session flag. Safe when no account exists.</summary>
    public void SignOut()
    {
        var account = GetCurrentAccount();
        if (account is null)
        {
            return;
        }

        account.IsSignedIn = false;
        account.UpdatedAt = DateTimeOffset.UtcNow;
        JsonFileStore.WriteAtomic(_accountFile, account);
    }

    /// <summary>
    /// Updates editable profile fields. Password and picture are managed
    /// separately; see <see cref="ChangePassword"/> / <see cref="SetProfilePicture"/>.
    /// </summary>
    public LocalAccount UpdateProfile(string username, string email, string? teamName, string? teamRole)
    {
        var account = RequireAccount();

        var name = username?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw new ArgumentException("A username is required.", nameof(username));
        }

        var trimmedEmail = email?.Trim() ?? string.Empty;
        if (trimmedEmail.Length > 0 && !IsValidEmail(trimmedEmail))
        {
            throw new ArgumentException("Enter a valid email address.", nameof(email));
        }

        var team = teamName?.Trim() ?? string.Empty;
        var role = teamRole?.Trim() ?? string.Empty;

        account.Username = name;
        account.Email = trimmedEmail;
        account.TeamName = team;
        account.TeamRole = team.Length == 0 ? string.Empty : role;
        account.SchemaVersion = LocalAccount.CurrentSchemaVersion;
        account.UpdatedAt = DateTimeOffset.UtcNow;

        JsonFileStore.WriteAtomic(_accountFile, account);
        return account;
    }

    /// <summary>Copies a local image into app data and points the account at it.</summary>
    public LocalAccount SetProfilePicture(string sourceImagePath)
    {
        var account = RequireAccount();
        account.Pfp = PfpStorage.Import(sourceImagePath, _pfpDirectory);
        account.UpdatedAt = DateTimeOffset.UtcNow;
        JsonFileStore.WriteAtomic(_accountFile, account);
        return account;
    }

    /// <summary>Removes the profile picture (back to generated initials).</summary>
    public LocalAccount ClearProfilePicture()
    {
        var account = RequireAccount();
        account.Pfp = string.Empty;
        account.UpdatedAt = DateTimeOffset.UtcNow;
        JsonFileStore.WriteAtomic(_accountFile, account);
        PfpStorage.ClearStored(_pfpDirectory);
        return account;
    }

    /// <summary>
    /// Changes the password after verifying the current one. New password
    /// must be at least 8 characters. Returns false when verification fails.
    /// </summary>
    public bool ChangePassword(string currentPassword, string newPassword)
    {
        var account = RequireAccount();

        if (!ScryptPasswordHasher.Verify(currentPassword, account.PasswordHash))
        {
            return false;
        }

        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 8)
        {
            throw new ArgumentException("Password must be at least 8 characters.", nameof(newPassword));
        }

        account.PasswordHash = ScryptPasswordHasher.Hash(newPassword);
        account.UpdatedAt = DateTimeOffset.UtcNow;
        JsonFileStore.WriteAtomic(_accountFile, account);
        return true;
    }

    private LocalAccount RequireAccount() =>
        GetCurrentAccount() ?? throw new InvalidOperationException("No local account exists.");
}
