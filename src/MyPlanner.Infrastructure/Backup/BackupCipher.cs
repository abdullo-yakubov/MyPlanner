using System.Buffers.Binary;
using System.Security.Cryptography;

namespace MyPlanner.Infrastructure.Backup;

/// <summary>
/// Контейнер резервной копии: «MPBK», версия формата, число итераций, соль, nonce, тег и шифртекст.
/// Ключ — PBKDF2-SHA256 от пароля, шифрование — AES-256-GCM. Заголовок входит в проверку целостности.
/// </summary>
internal static class BackupCipher
{
    public const byte FormatVersion = 1;

    private const int Iterations = 600_000;
    private const int MinIterations = 100_000;
    private const int MaxIterations = 2_000_000;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;
    private const int AuthenticatedHeaderSize = 4 + 1 + 4 + SaltSize + NonceSize;
    private const int HeaderSize = AuthenticatedHeaderSize + TagSize;

    private static ReadOnlySpan<byte> Magic => "MPBK"u8;

    public static byte[] Encrypt(ReadOnlySpan<byte> plain, string password)
    {
        var result = new byte[HeaderSize + plain.Length];
        var span = result.AsSpan();

        Magic.CopyTo(span);
        span[4] = FormatVersion;
        BinaryPrimitives.WriteInt32LittleEndian(span[5..], Iterations);
        var salt = span.Slice(9, SaltSize);
        var nonce = span.Slice(9 + SaltSize, NonceSize);
        RandomNumberGenerator.Fill(salt);
        RandomNumberGenerator.Fill(nonce);

        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(
                nonce,
                plain,
                span[HeaderSize..],
                span.Slice(AuthenticatedHeaderSize, TagSize),
                span[..AuthenticatedHeaderSize]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        return result;
    }

    /// <summary>Возвращает null, если файл не является копией MyPlanner известной версии.</summary>
    /// <exception cref="CryptographicException">Неверный пароль или файл повреждён.</exception>
    public static byte[]? Decrypt(ReadOnlySpan<byte> data, string password)
    {
        if (data.Length < HeaderSize || !data[..4].SequenceEqual(Magic) || data[4] != FormatVersion)
        {
            return null;
        }

        // Число итераций читается из файла, поэтому ограничено: иначе чужой файл мог бы «подвесить» приложение.
        var iterations = BinaryPrimitives.ReadInt32LittleEndian(data[5..]);
        if (iterations is < MinIterations or > MaxIterations)
        {
            return null;
        }

        var salt = data.Slice(9, SaltSize);
        var nonce = data.Slice(9 + SaltSize, NonceSize);
        var plain = new byte[data.Length - HeaderSize];
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, KeySize);
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(
                nonce,
                data[HeaderSize..],
                data.Slice(AuthenticatedHeaderSize, TagSize),
                plain,
                data[..AuthenticatedHeaderSize]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        return plain;
    }
}
