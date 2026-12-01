using System.Security.Cryptography;
using System.Text;

namespace SmartFlow.Api.Endpoints;

/// <summary>
/// Compares API keys without revealing through response timing how much of a key was correct
/// or how long the expected key is.
/// </summary>
public static class ApiKeyComparison
{
    public static bool Matches(string expected, string provided) =>
        CryptographicOperations.FixedTimeEquals(ToComparableBytes(expected), ToComparableBytes(provided));

    /// <summary>
    /// The bytes that are compared for a key: its SHA-256 hash, always 32 bytes.
    /// FixedTimeEquals is only constant-time for inputs of equal length; hashing guarantees that.
    /// </summary>
    public static byte[] ToComparableBytes(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
