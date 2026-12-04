using System.Text.Json.Serialization;

namespace PlayState.Core.Models;

/// <summary>
/// Local-only account. No server, no session token; <see cref="IsSignedIn"/>
/// is the persisted session flag that keeps a user signed in until an
/// explicit sign-out. Older schema v1 files (username + hash + createdAt)
/// still load; missing fields fall back to defaults and are upgraded on write.
/// </summary>
public sealed class LocalAccount
{
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string Username { get; set; } = string.Empty;

    /// <summary>Contact + sign-in address. Optional on legacy v1 accounts; required for new accounts.</summary>
    public string Email { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// Profile picture: an absolute path to a local image file owned by the
    /// app (see <c>PfpStorage</c>). Empty means render generated initials.
    /// </summary>
    public string Pfp { get; set; } = string.Empty;

    /// <summary>Team name; empty when the user is not part of a team.</summary>
    public string TeamName { get; set; } = string.Empty;

    /// <summary>Role within <see cref="TeamName"/>; only meaningful when <see cref="HasTeam"/>.</summary>
    public string TeamRole { get; set; } = string.Empty;

    /// <summary>Persisted session flag: true until an explicit sign-out.</summary>
    public bool IsSignedIn { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore]
    public bool HasTeam => !string.IsNullOrWhiteSpace(TeamName);

    [JsonIgnore]
    public bool HasPfp => !string.IsNullOrWhiteSpace(Pfp);

    [JsonIgnore]
    public string PfpInitial =>
        string.IsNullOrWhiteSpace(Username)
            ? (string.IsNullOrWhiteSpace(Email) ? "?" : Email.Trim()[0].ToString().ToUpperInvariant())
            : Username.Trim()[0].ToString().ToUpperInvariant();
}
