using System.Globalization;
using System.Security.Cryptography;
using MyPlanner.Application.Abstractions;

namespace MyPlanner.Infrastructure.Security;

/// <summary>
/// Хеширование PIN через PBKDF2-HMAC-SHA256 со случайной солью.
/// Формат хранения: <c>PBKDF2-SHA256$итерации$соль(base64)$хеш(base64)</c>.
/// </summary>
public sealed class Pbkdf2PinHasher : IPinHasher
{
    /// <summary>Рекомендация OWASP для PBKDF2-HMAC-SHA256.</summary>
    public const int DefaultIterations = 600_000;

    private const string Prefix = "PBKDF2-SHA256";
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int MinIterations = 100_000;

    private readonly int _iterations;

    public Pbkdf2PinHasher()
        : this(DefaultIterations)
    {
    }

    /// <param name="iterations">Количество итераций, не меньше 100 000. В продукте используется значение по умолчанию.</param>
    public Pbkdf2PinHasher(int iterations)
    {
        if (iterations < MinIterations)
        {
            throw new ArgumentOutOfRangeException(nameof(iterations), "Количество итераций слишком мало.");
        }

        _iterations = iterations;
    }

    public string Hash(string pin)
    {
        ArgumentException.ThrowIfNullOrEmpty(pin);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(pin, salt, _iterations, HashAlgorithmName.SHA256, KeySize);

        return string.Join(
            '$',
            Prefix,
            _iterations.ToString(CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(key));
    }

    public bool Verify(string pin, string storedHash)
    {
        if (string.IsNullOrEmpty(pin) || string.IsNullOrEmpty(storedHash))
        {
            return false;
        }

        var parts = storedHash.Split('$');
        if (parts.Length != 4 || parts[0] != Prefix)
        {
            return false;
        }

        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
            || iterations < MinIterations)
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(pin, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
