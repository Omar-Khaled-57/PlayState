using PlayState.Core.Models;
using PlayState.Core.Security;
using PlayState.Core.Storage;

namespace PlayState.Core.Tests;

public sealed class LocalAuthServiceTests : IDisposable
{
    private readonly string _directory;
    private readonly string _accountFile;

    public LocalAuthServiceTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "playstate-auth-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _accountFile = Path.Combine(_directory, "account.json");
    }

    [Fact]
    public void First_run_creates_account_and_then_logs_in()
    {
        var service = new LocalAuthService(_accountFile);
        Assert.False(service.HasAccount);

        var account = service.CreateAccount("rina", "playstate-2026");

        Assert.True(service.HasAccount);
        Assert.Equal("rina", account.Username);
        Assert.StartsWith("scrypt$", account.PasswordHash);
        Assert.DoesNotContain("playstate-2026", File.ReadAllText(_accountFile));
        Assert.NotNull(service.Login("rina", "playstate-2026"));
    }

    [Fact]
    public void Wrong_username_or_password_is_rejected()
    {
        var account = new LocalAccount
        {
            Username = "rina",
            PasswordHash = ScryptPasswordHasher.Hash("playstate-2026", 1024, 8, 1)
        };
        JsonFileStore.WriteAtomic(_accountFile, account);

        var service = new LocalAuthService(_accountFile);

        Assert.Null(service.Login("someone-else", "playstate-2026"));
        Assert.Null(service.Login("rina", "wrong-password"));
    }

    [Fact]
    public void Create_account_refuses_second_account()
    {
        var service = new LocalAuthService(_accountFile);
        service.CreateAccount("rina", "playstate-2026");

        Assert.Throws<InvalidOperationException>(() => service.CreateAccount("other", "another-pass"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
