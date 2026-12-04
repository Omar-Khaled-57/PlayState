namespace PlayState.Core.Storage;

/// <summary>
/// Profile-picture storage. The app is local-only, so a chosen image is
/// copied into app data rather than referenced in place; the account
/// stores the copied absolute path. No network access.
/// </summary>
public static class PfpStorage
{
    /// <summary>Raster formats WPF can render from a local file.</summary>
    public static readonly string[] AllowedExtensions =
        [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".ico"];

    public const string BaseFileName = "pfp";
    public const string AvatarFolderName = "avatars";

    /// <summary>Dialog filter fragment for image pickers.</summary>
    public const string ImageDialogFilter =
        "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.ico|All files|*.*";

    /// <summary>Avatar folder beside the default app-data account file.</summary>
    public static string PfpDirectory => Path.Combine(StoragePaths.AppDataDirectory, AvatarFolderName);

    /// <summary>Avatar folder beside a specific account file.</summary>
    public static string PfpDirectoryFor(string accountFile) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(accountFile)) ?? ".", AvatarFolderName);

    public static bool IsSupportedImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path).ToLowerInvariant();
        return AllowedExtensions.Contains(extension);
    }

    /// <summary>
    /// Copies <paramref name="sourcePath"/> into <paramref name="targetDirectory"/>
    /// as <c>pfp.&lt;ext&gt;</c>, replacing any previous picture, and returns
    /// the stored absolute path. Throws <see cref="ArgumentException"/> when
    /// the source is missing or not a supported image type.
    /// </summary>
    public static string Import(string sourcePath, string targetDirectory)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            throw new ArgumentException("The selected image file does not exist.", nameof(sourcePath));
        }

        if (!IsSupportedImage(sourcePath))
        {
            throw new ArgumentException(
                "Unsupported image type. Choose a PNG, JPG, BMP, GIF, TIFF, or ICO file.",
                nameof(sourcePath));
        }

        Directory.CreateDirectory(targetDirectory);
        RemoveStored(targetDirectory);

        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        var target = Path.Combine(targetDirectory, BaseFileName + extension);
        File.Copy(sourcePath, target, overwrite: true);
        return Path.GetFullPath(target);
    }

    /// <summary>Deletes app-owned picture copies in <paramref name="directory"/>. Safe when nothing is stored.</summary>
    public static void ClearStored(string directory)
    {
        try
        {
            RemoveStored(directory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort: a stray image file is harmless once the account no longer points at it.
        }
    }

    /// <summary>Removes a whole avatar folder (used by full local-data reset).</summary>
    public static void ClearDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort cleanup.
        }
    }

    private static void RemoveStored(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var existing in Directory.EnumerateFiles(directory, BaseFileName + ".*"))
        {
            File.Delete(existing);
        }
    }
}
