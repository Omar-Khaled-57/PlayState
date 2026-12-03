using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Generators;

namespace PlayState.Core.Security;

/// <summary>
/// scrypt password storage. The stored string is versioned by its parameters:
/// scrypt$N$r$p$salt$hash. Verification always uses the stored parameters so
/// cost can be raised later without invalidating existing accounts.
/// </summary>
public static class ScryptPasswordHasher
{
    public const int DefaultN = 1 << 17;
    public const int DefaultR = 8;
    public const int DefaultP = 1;
    public const int SaltBytes = 16;
    public const int KeyBytes = 32;

    // Upper bounds keep a hand-edited or corrupted account hash from
    // forcing unbounded CPU/memory work during login. The default is
    // N=131072, r=8, p=1; these caps allow some future hardening while
    // keeping the worst case in the hundreds-of-megabytes range.
    internal const int MaxN = 1 << 18;
    internal const int MaxR = 16;
    internal const int MaxP = 16;

    public static string Hash(string password) =>
        Hash(password, DefaultN, DefaultR, DefaultP);

    public static string Hash(
        string password,
        int n,
        int r,
        int p,
        int saltBytes = SaltBytes,
        int keyBytes = KeyBytes)
    {
        ArgumentNullException.ThrowIfNull(password);
        ValidateParameters(n, r, p);
        if (saltBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(saltBytes));
        }

        if (keyBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(keyBytes));
        }

        var salt = RandomNumberGenerator.GetBytes(saltBytes);
        var key = SCrypt.Generate(Encoding.UTF8.GetBytes(password), salt, n, r, p, keyBytes);

        return string.Join(
            '$',
            "scrypt",
            n.ToString(),
            r.ToString(),
            p.ToString(),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(key));
    }

    public static bool Verify(string? password, string? stored)
    {
        if (password is null || stored is null)
        {
            return false;
        }

        var parts = stored.Split('$');
        if (parts.Length != 6 || !string.Equals(parts[0], "scrypt", StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(parts[1], out var n) ||
            !int.TryParse(parts[2], out var r) ||
            !int.TryParse(parts[3], out var p))
        {
            return false;
        }

        try
        {
            ValidateParameters(n, r, p);
            var salt = Convert.FromBase64String(parts[4]);
            var expected = Convert.FromBase64String(parts[5]);
            var actual = SCrypt.Generate(Encoding.UTF8.GetBytes(password), salt, n, r, p, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or OverflowException)
        {
            return false;
        }
    }

    /// <summary>
    /// Exposed for the RFC 7914 test vector; not used by account creation.
    /// </summary>
    public static string DeriveHex(string password, string salt, int n, int r, int p, int keyLength)
    {
        ValidateParameters(n, r, p);
        var key = SCrypt.Generate(
            Encoding.UTF8.GetBytes(password),
            Encoding.UTF8.GetBytes(salt),
            n,
            r,
            p,
            keyLength);

        return Convert.ToHexString(key).ToLowerInvariant();
    }

    private static void ValidateParameters(int n, int r, int p)
    {
        if (n <= 1 || (n & (n - 1)) != 0 || n > MaxN)
        {
            throw new ArgumentOutOfRangeException(nameof(n), $"N must be a power of two greater than 1 and at most {MaxN}.");
        }

        if (r <= 0 || r > MaxR)
        {
            throw new ArgumentOutOfRangeException(nameof(r));
        }

        if (p <= 0 || p > MaxP)
        {
            throw new ArgumentOutOfRangeException(nameof(p));
        }
    }
}
