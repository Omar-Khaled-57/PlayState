using System.Text.Json;

namespace PlayState.Core.Storage;

/// <summary>
/// JSON persistence with atomic replacement and a one-generation backup.
/// Integrity problems are surfaced by <see cref="Read{T}"/> and handled by
/// <see cref="TryRead{T}"/>, which can fall back to the backup without losing
/// the original file.
/// </summary>
public static class JsonFileStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string BackupPath(string path) => Path.ChangeExtension(path, ".bak");

    public static string TemporaryPath(string path) => path + ".tmp";

    public static T? Read<T>(string path) where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Could not read '{path}'.", exception);
        }
    }

    /// <summary>
    /// Reads a file, then its backup, without throwing. The optional validator
    /// rejects valid JSON with an unusable shape or unsupported schema version.
    /// </summary>
    public static bool TryRead<T>(
        string path,
        out T? value,
        out string? warning,
        Func<T, bool>? validate = null) where T : class
    {
        value = null;
        var messages = new List<string>();

        foreach (var candidate in new[] { path, TemporaryPath(path), BackupPath(path) })
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            try
            {
                var loaded = Read<T>(candidate);
                if (loaded is null)
                {
                    messages.Add($"'{candidate}' did not contain data.");
                    continue;
                }

                if (validate is not null && !validate(loaded))
                {
                    messages.Add($"'{candidate}' has an unsupported format or schema version.");
                    continue;
                }

                value = loaded;
                warning = messages.Count == 0 ? null : string.Join(" ", messages);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                messages.Add(exception.Message);
            }
        }

        warning = messages.Count == 0 ? null : string.Join(" ", messages);
        return false;
    }

    /// <summary>
    /// Writes through a temporary file. Set <paramref name="preserveBackup"/>
    /// when the current file is unreadable but its backup is the only good
    /// copy; otherwise the corrupt primary would be copied over that backup.
    /// </summary>
    public static void WriteAtomic<T>(string path, T value, bool preserveBackup = false)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = TemporaryPath(path);
        var json = JsonSerializer.Serialize(value, Options);
        try
        {
            File.WriteAllText(temporary, json);

            if (!preserveBackup && File.Exists(path))
            {
                File.Copy(path, BackupPath(path), overwrite: true);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            // A failed copy or move must not leave staging data behind. A
            // completed `.tmp` is still a valid recovery candidate after a
            // process crash, but normal exceptions clean up after themselves.
            if (File.Exists(temporary))
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Preserve the original write failure; recovery can still
                    // read a complete temporary file if deletion is refused.
                }
            }
        }
    }
}
