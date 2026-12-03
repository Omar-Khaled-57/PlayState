namespace PlayState.Core.Models;

public sealed class LocalAccount
{
    public int SchemaVersion { get; set; } = 1;
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
