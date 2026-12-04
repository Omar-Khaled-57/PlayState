using PlayState.Core.Models;
using PlayState.Core.Security;
using PlayState.Core.Storage;

namespace PlayState.Core.Tests;

/// <summary>
/// Coverage for the sign-in gate additions: full profile fields, persisted
/// session flag, profile editing, password change, profile picture storage,
/// and email validation.
/// </summary>
public sealed class LocalAccountProfileTests : IDisposable
{
    private readonly string _directory;
    private readonly string _accountFile;

    public LocalAccountProfileTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "playstate-profile-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _accountFile = Path.Combine(_directory, "account.json");
    }

    // ---------- sign-up / profile fields ----------

    [Fact]
    public void Create_account_persists_email_pfp_team_and_signed_in()
    {
        var source = WriteTempImage(".png");
        var service = new LocalAuthService(_accountFile);

        var account = service.CreateAccount(
            "rina",
            "playstate-2026",
            email: "rina@example.com",
            pfpSourcePath: source,
            teamName: "Studio",
            teamRole: "Designer");

        Assert.Equal(LocalAccount.CurrentSchemaVersion, account.SchemaVersion);
        Assert.Equal("rina", account.Username);
        Assert.Equal("rina@example.com", account.Email);
        Assert.True(account.IsSignedIn);
        Assert.True(account.HasTeam);
        Assert.Equal("Studio", account.TeamName);
        Assert.Equal("Designer", account.TeamRole);
        Assert.True(account.HasPfp);
        Assert.True(File.Exists(account.Pfp));
        Assert.StartsWith("scrypt$", account.PasswordHash);

        // Nothing secret or plaintext on disk.
        var onDisk = File.ReadAllText(_accountFile);
        Assert.DoesNotContain("playstate-2026", onDisk);

        // Round trip through a fresh service reads the persisted shape.
        var reloaded = new LocalAuthService(_accountFile).GetCurrentAccount();
        Assert.NotNull(reloaded);
        Assert.Equal("rina@example.com", reloaded!.Email);
        Assert.Equal("Studio", reloaded.TeamName);
        Assert.Equal("Designer", reloaded.TeamRole);
        Assert.True(reloaded.IsSignedIn);
        Assert.True(File.Exists(reloaded.Pfp));
    }

    [Fact]
    public void Create_account_without_team_or_pfp_defaults_cleanly()
    {
        var service = new LocalAuthService(_accountFile);

        var account = service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);

        Assert.False(account.HasTeam);
        Assert.Equal(string.Empty, account.TeamName);
        Assert.Equal(string.Empty, account.TeamRole);
        Assert.False(account.HasPfp);
        Assert.Equal(string.Empty, account.Pfp);
    }

    [Fact]
    public void Team_role_is_cleared_when_team_is_removed()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, "Studio", "Designer");

        var updated = service.UpdateProfile("rina", "rina@example.com", teamName: null, teamRole: "Designer");

        Assert.False(updated.HasTeam);
        Assert.Equal(string.Empty, updated.TeamName);
        Assert.Equal(string.Empty, updated.TeamRole);
    }

    [Fact]
    public void Invalid_email_is_rejected_on_create_and_update()
    {
        var service = new LocalAuthService(_accountFile);

        Assert.Throws<ArgumentException>(() =>
            service.CreateAccount("rina", "playstate-2026", "not-an-email", null, null, null));

        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);
        Assert.Throws<ArgumentException>(() => service.UpdateProfile("rina", "nope@", null, null));
    }

    [Fact]
    public void Update_profile_persists_username_email_and_team()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);

        var updated = service.UpdateProfile("rina2", "rina@work.example", "Core", "Lead");

        Assert.Equal("rina2", updated.Username);
        Assert.Equal("rina@work.example", updated.Email);
        Assert.Equal("Core", updated.TeamName);
        Assert.Equal("Lead", updated.TeamRole);

        // Sign-in now uses the new username.
        Assert.NotNull(service.Login("rina2", "playstate-2026"));
        Assert.Null(service.Login("rina", "playstate-2026"));
    }

    [Fact]
    public void Update_profile_requires_username()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);

        Assert.Throws<ArgumentException>(() => service.UpdateProfile("   ", "rina@example.com", null, null));
    }

    // ---------- session persistence ----------

    [Fact]
    public void Signed_in_persists_across_instances_until_signed_out()
    {
        var service = new LocalAuthService(_accountFile);
        Assert.False(service.IsSignedIn);

        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);
        Assert.True(service.IsSignedIn);
        Assert.True(new LocalAuthService(_accountFile).IsSignedIn);

        // Re-login path also sets the flag.
        service.SignOut();
        Assert.False(new LocalAuthService(_accountFile).IsSignedIn);
        Assert.True(service.HasAccount); // account itself is kept

        Assert.NotNull(service.Login("rina", "playstate-2026"));
        Assert.True(new LocalAuthService(_accountFile).IsSignedIn);
    }

    [Fact]
    public void Sign_out_does_not_resurrect_session_from_backup()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);

        service.SignOut();

        // Even if a stray backup exists, the persisted flag read from the
        // primary file wins.
        var fresh = new LocalAuthService(_accountFile);
        Assert.False(fresh.IsSignedIn);
        Assert.NotNull(fresh.GetCurrentAccount());
        Assert.False(fresh.GetCurrentAccount()!.IsSignedIn);
    }

    [Fact]
    public void Sign_out_with_no_account_is_a_no_op()
    {
        var service = new LocalAuthService(_accountFile);
        service.SignOut(); // must not throw or create a file
        Assert.False(service.HasAccount);
        Assert.False(service.IsSignedIn);
    }

    [Fact]
    public void Login_by_email_is_case_insensitive_and_username_is_exact()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("Rina", "playstate-2026", "Rina@Example.com", null, null, null);

        Assert.NotNull(service.Login("rina@example.com", "playstate-2026"));
        Assert.NotNull(service.Login("RINA@EXAMPLE.COM", "playstate-2026"));
        Assert.NotNull(service.Login("Rina", "playstate-2026"));
        Assert.Null(service.Login("rina", "playstate-2026")); // username case-sensitive
        Assert.Null(service.Login("", "playstate-2026"));
        Assert.Null(service.Login("rina@example.com", "wrong-password"));
    }

    // ---------- password change ----------

    [Fact]
    public void Change_password_requires_current_and_min_length()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);

        Assert.False(service.ChangePassword("wrong-current", "new-password-123"));
        Assert.Throws<ArgumentException>(() => service.ChangePassword("playstate-2026", "short"));

        // Original password still works after failed attempts.
        Assert.NotNull(service.Login("rina", "playstate-2026"));

        Assert.True(service.ChangePassword("playstate-2026", "new-password-123"));
        Assert.Null(service.Login("rina", "playstate-2026"));
        Assert.NotNull(service.Login("rina", "new-password-123"));

        var onDisk = File.ReadAllText(_accountFile);
        Assert.DoesNotContain("new-password-123", onDisk);
    }

    // ---------- profile picture ----------

    [Fact]
    public void Set_and_clear_profile_picture_copies_local_file()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);

        var source = WriteTempImage(".png");
        var account = service.SetProfilePicture(source);

        Assert.True(account.HasPfp);
        Assert.True(File.Exists(account.Pfp));
        Assert.NotEqual(Path.GetFullPath(source), Path.GetFullPath(account.Pfp)); // copied, not referenced
        Assert.EndsWith(".png", account.Pfp);

        // Replacing with a different extension removes the old copy.
        var jpg = WriteTempImage(".jpg");
        var replaced = service.SetProfilePicture(jpg);
        Assert.EndsWith(".jpg", replaced.Pfp);
        Assert.False(File.Exists(account.Pfp)); // old png copy removed

        var cleared = service.ClearProfilePicture();
        Assert.False(cleared.HasPfp);
        Assert.Equal(string.Empty, cleared.Pfp);
        Assert.False(File.Exists(replaced.Pfp));
    }

    [Fact]
    public void Profile_picture_rejects_missing_and_unsupported_files()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("rina", "playstate-2026", "rina@example.com", null, null, null);

        Assert.Throws<ArgumentException>(() => service.SetProfilePicture(Path.Combine(_directory, "missing.png")));

        var txt = Path.Combine(_directory, "note.txt");
        File.WriteAllText(txt, "hello");
        Assert.Throws<ArgumentException>(() => service.SetProfilePicture(txt));
    }

    [Fact]
    public void Pfp_storage_supports_common_raster_types()
    {
        Assert.True(PfpStorage.IsSupportedImage("a.PNG"));
        Assert.True(PfpStorage.IsSupportedImage("a.jpeg"));
        Assert.True(PfpStorage.IsSupportedImage("a.bmp"));
        Assert.True(PfpStorage.IsSupportedImage("a.gif"));
        Assert.False(PfpStorage.IsSupportedImage("a.svg"));
        Assert.False(PfpStorage.IsSupportedImage("a.txt"));
        Assert.False(PfpStorage.IsSupportedImage(""));
        Assert.False(PfpStorage.IsSupportedImage(null));
    }

    // ---------- email validation ----------

    [Theory]
    [InlineData("rina@example.com", true)]
    [InlineData("rina@example.co.uk", true)]
    [InlineData("rina+tag@example.com", true)]
    [InlineData("rina@localhost", false)]
    [InlineData("rina@", false)]
    [InlineData("@example.com", false)]
    [InlineData("rina example.com", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Email_validation(string? email, bool expected) =>
        Assert.Equal(expected, LocalAuthService.IsValidEmail(email));

    // ---------- schema compatibility ----------

    [Fact]
    public void Legacy_v1_account_still_loads_and_logs_in()
    {
        var legacy = """
        {
          "schemaVersion": 1,
          "username": "rina",
          "passwordHash": "PLACEHOLDER",
          "createdAt": "2026-01-01T00:00:00+00:00"
        }
        """.Replace("PLACEHOLDER", ScryptPasswordHasher.Hash("playstate-2026", 1024, 8, 1));

        File.WriteAllText(_accountFile, legacy);

        var service = new LocalAuthService(_accountFile);
        var account = service.GetCurrentAccount();

        Assert.NotNull(account);
        Assert.Equal(1, account!.SchemaVersion);
        Assert.Equal(string.Empty, account.Email);
        Assert.False(account.HasTeam);
        Assert.False(account.IsSignedIn); // v1 files predate the session flag
        Assert.Equal("R", account.PfpInitial);
        Assert.NotNull(service.Login("rina", "playstate-2026")); // login still works
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string WriteTempImage(string extension)
    {
        var path = Path.Combine(_directory, "source-" + Guid.NewGuid().ToString("N") + extension);
        // PfpStorage copies bytes; it does not decode image content.
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4]);
        return path;
    }
}
