namespace PlayState.Core.Storage;

public static class StoragePaths
{
    public const string AppFolderName = "PlayState";

    public static string AppDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppFolderName);

    public static string AccountFile => Path.Combine(AppDataDirectory, "account.json");
    public static string AccountBackupFile => Path.Combine(AppDataDirectory, "account.bak");
    public static string WorkspaceFile => Path.Combine(AppDataDirectory, "workspace.json");
    public static string WorkspaceBackupFile => Path.Combine(AppDataDirectory, "workspace.bak");

    public static void EnsureDirectory() => Directory.CreateDirectory(AppDataDirectory);
}
