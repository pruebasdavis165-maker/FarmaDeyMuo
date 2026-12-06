using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace FarmaDeyMuo.Api.Common.Auth;

public interface IPasswordHasher
{
    string Hash(string secret);
    bool Verify(string secret, string encodedHash);
}

/// <summary>
/// Hashing seguro con Argon2id para contraseñas y PINs de supervisor.
/// Formato almacenado: argon2id$v=19$m=32768,t=3,p=2$&lt;saltBase64&gt;$&lt;hashBase64&gt;
/// </summary>
public class Argon2PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int MemorySizeKb = 32768; // 32 MB — seguro y ligero para Render Free (512 MB RAM)
    private const int Iterations = 3;
    private const int Parallelism = 2;

    public string Hash(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = ComputeHash(secret, salt, MemorySizeKb, Iterations, Parallelism);

        return $"argon2id$v=19$m={MemorySizeKb},t={Iterations},p={Parallelism}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public bool Verify(string secret, string encodedHash)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(encodedHash))
            return false;

        var parts = encodedHash.Split('$');
        if (parts.Length != 5 || parts[0] != "argon2id")
            return false;

        try
        {
            var paramParts = parts[2].Split(',');
            var m = int.Parse(paramParts[0].Split('=')[1]);
            var t = int.Parse(paramParts[1].Split('=')[1]);
            var p = int.Parse(paramParts[2].Split('=')[1]);
            var salt = Convert.FromBase64String(parts[3]);
            var expectedHash = Convert.FromBase64String(parts[4]);

            var actualHash = ComputeHash(secret, salt, m, t, p);
            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }
        catch
        {
            return false;
        }
    }

    private static byte[] ComputeHash(string secret, byte[] salt, int memoryKb, int iterations, int parallelism)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(secret))
        {
            Salt = salt,
            DegreeOfParallelism = parallelism,
            MemorySize = memoryKb,
            Iterations = iterations
        };
        return argon2.GetBytes(HashSize);
    }
}
