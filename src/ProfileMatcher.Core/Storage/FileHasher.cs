using System.Security.Cryptography;

namespace ProfileMatcher.Core.Storage;

public static class FileHasher
{
    /// <summary>SHA-256 of the file content as upper-case hex.</summary>
    public static string Sha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
