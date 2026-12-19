using System.Security.Cryptography;
using System.Text;

namespace TrainArena.Game;

/// <summary>Random secrets for host and player rejoin, compared in constant time.</summary>
public static class SessionTokens
{
    public static string New() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public static bool Matches(string expected, string? actual) =>
        actual is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
}
