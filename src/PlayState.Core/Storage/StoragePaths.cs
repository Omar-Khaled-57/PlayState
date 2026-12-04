namespace PlayState.Core.Storage;

/// <summary>
/// Single source for local file locations. Everything lives under
/// `%APPDATA%\PlayState\`; no environment variables are read. No database.
/// </summary>
public static class StoragePaths
{
    /// <summary>Folder name under `%APPDATA%`.</summary>
    public const string AppFolderName = "PlayState";

    /// <summary>`%APPDATA%\PlayState\` (created on demand).</summary>
    public static string AppDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppFolderName);

    /// <summary>`account.json` — local `LocalAccount`; required to enter the workspace.</summary>
    public static string AccountFile => Path.Combine(AppDataDirectory, "account.json");

    /// <summary>`account.bak` — one-generation backup; never used to resurrect a signed-out/deleted account.</summary>
    public static string AccountBackupFile => Path.Combine(AppDataDirectory, "account.bak");

    /// <summary>`workspace.json` — `WorkspaceState` (machines + settings).</summary>
    public static string WorkspaceFile => Path.Combine(AppDataDirectory, "workspace.json");

    /// <summary>`workspace.bak` — one-generation backup; readable as recovery for workspace only.</summary>
    public static string WorkspaceBackupFile => Path.Combine(AppDataDirectory, "workspace.bak");

    /// <summary>Creates <see cref="AppDataDirectory"/> if missing.</summary>
    public static void EnsureDirectory() => Directory.CreateDirectory(AppDataDirectory);
}
