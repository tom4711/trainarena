using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;

namespace TrainArena.Hosting;

/// <summary>
/// Who may use the host UI, the editor and the admin API. Azubis share the LAN with the host
/// laptop, so these are limited to requests from the host machine itself, or to browsers that
/// signed in with the admin PIN (<c>TRAINARENA_ADMIN_PIN</c>).
/// Inside a container every request looks remote (bridge network), so without a PIN the
/// container keeps the old open behaviour unless <c>TrainArena:AdminOpenWithoutPin</c> says otherwise.
/// </summary>
public sealed partial class AdminAccess
{
    public const string CookieName = "trainarena.admin";
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LocalAddressCacheTtl = TimeSpan.FromSeconds(30);

    private readonly string? _pin;
    private readonly bool _openWithoutPin;
    private readonly TimeProvider _time;
    private readonly ILogger<AdminAccess> _logger;
    private readonly ConcurrentDictionary<string, FailedLogins> _failures = new();
    private readonly object _addressGate = new();
    private HashSet<IPAddress> _localAddresses = [];
    private DateTimeOffset _localAddressesRead = DateTimeOffset.MinValue;

    public AdminAccess(IConfiguration configuration, TimeProvider time, ILogger<AdminAccess> logger)
    {
        var pin = configuration["TrainArena:AdminPin"] ?? Environment.GetEnvironmentVariable("TRAINARENA_ADMIN_PIN");
        _pin = string.IsNullOrWhiteSpace(pin) ? null : pin.Trim();
        _openWithoutPin = configuration.GetValue<bool?>("TrainArena:AdminOpenWithoutPin")
            ?? string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase);
        _time = time;
        _logger = logger;
    }

    public bool PinConfigured => _pin is not null;

    /// <summary>True when the open container default applies (no PIN, cannot tell local from remote).</summary>
    public bool OpenToEveryone => _pin is null && _openWithoutPin;

    public bool IsAdmin(HttpContext context) =>
        OpenToEveryone || IsLocalRequest(context) || HasValidCookie(context);

    public bool IsLocalRequest(HttpContext context)
    {
        if (!IsOwnHostName(context.Request.Host.Host))
        {
            return false;
        }

        var remote = context.Connection.RemoteIpAddress;
        if (remote is null)
        {
            return true; // in-process (TestServer); Kestrel always sets the address
        }

        if (remote.IsIPv4MappedToIPv6)
        {
            remote = remote.MapToIPv4();
        }

        return IPAddress.IsLoopback(remote) || LocalAddresses().Contains(remote);
    }

    /// <summary>
    /// DNS rebinding: a foreign site can point its own domain at 127.0.0.1, and its pages then look
    /// like same-origin calls from the host machine. So the address only counts when the server was
    /// called by IP address or by a name of this machine; under any other name the PIN is needed (#98).
    /// </summary>
    public static bool IsOwnHostName(string host) =>
        IPAddress.TryParse(host.Trim('[', ']'), out _)
        || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
        || host.Equals($"{Environment.MachineName}.local", StringComparison.OrdinalIgnoreCase);

    public LoginResult TryLogin(HttpContext context, string? pin)
    {
        if (_pin is null)
        {
            return LoginResult.NoPinConfigured;
        }

        var key = context.Connection.RemoteIpAddress?.ToString() ?? "local";
        var now = _time.GetUtcNow();
        if (_failures.TryGetValue(key, out var failed) && failed.LockedUntil > now)
        {
            return LoginResult.LockedOut;
        }

        if (!FixedEquals(_pin, pin?.Trim() ?? ""))
        {
            var count = (failed?.Count ?? 0) + 1;
            _failures[key] = count >= MaxFailedAttempts
                ? new FailedLogins(0, now + LockoutDuration)
                : new FailedLogins(count, DateTimeOffset.MinValue);
            LogWrongPin(key, count, MaxFailedAttempts);
            return count >= MaxFailedAttempts ? LoginResult.LockedOut : LoginResult.WrongPin;
        }

        _failures.TryRemove(key, out _);
        context.Response.Cookies.Append(CookieName, CookieValue(_pin), new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            IsEssential = true,
            Secure = context.Request.IsHttps,
            MaxAge = TimeSpan.FromDays(30),
        });
        return LoginResult.Ok;
    }

    private bool HasValidCookie(HttpContext context) =>
        _pin is not null
        && context.Request.Cookies.TryGetValue(CookieName, out var value)
        && FixedEquals(CookieValue(_pin), value ?? "");

    /// <summary>Derived from the PIN, so changing the PIN signs every browser out.</summary>
    private static string CookieValue(string pin) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(pin), "trainarena-admin-v1"u8));

    private static bool FixedEquals(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));

    private HashSet<IPAddress> LocalAddresses()
    {
        lock (_addressGate)
        {
            var now = _time.GetUtcNow();
            if (now - _localAddressesRead < LocalAddressCacheTtl)
            {
                return _localAddresses;
            }

            var addresses = new HashSet<IPAddress>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                    {
                        addresses.Add(unicast.Address);
                    }
                }
            }
            catch (NetworkInformationException)
            {
                // fall back to loopback only
            }

            _localAddresses = addresses;
            _localAddressesRead = now;
            return addresses;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Wrong admin PIN from {Address} (attempt {Attempt} of {MaxAttempts})")]
    private partial void LogWrongPin(string address, int attempt, int maxAttempts);

    private sealed record FailedLogins(int Count, DateTimeOffset LockedUntil);
}

public enum LoginResult
{
    Ok,
    WrongPin,
    LockedOut,
    NoPinConfigured,
}
