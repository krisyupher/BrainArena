using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using BrainArena.Application.Common;

namespace BrainArena.Application.Auth;

/// <summary>
/// One-time SMS codes, in memory (singleton, like ChatRateLimiter). A restart drops pending codes,
/// which only means asking for a new one. Codes are stored hashed and compared in constant time.
/// </summary>
public sealed class PhoneVerificationStore(TimeProvider timeProvider)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    public const int MaxAttempts = 5;

    private sealed record Entry(byte[] CodeHash, DateTimeOffset ExpiresAt, int Attempts);

    private readonly ConcurrentDictionary<string, Entry> _entries = new();

    // Kept apart from the code itself: using or burning a code must not reset the cooldown, or
    // "ask, guess wrong 5 times, ask again" would send SMS to any number without limit.
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastIssuedAt = new();
    private readonly Lock _gate = new();

    /// <summary>Creates a fresh 6-digit code for the number, replacing any earlier one.</summary>
    public string Issue(string phoneNumber)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_lastIssuedAt.TryGetValue(phoneNumber, out var lastIssued) && now - lastIssued < ResendCooldown)
            {
                throw new AppException("Wait a minute before asking for another code.", 429);
            }

            foreach (var (key, entry) in _entries)
            {
                if (entry.ExpiresAt <= now)
                {
                    _entries.TryRemove(key, out _);
                }
            }

            foreach (var (key, issuedAt) in _lastIssuedAt)
            {
                if (now - issuedAt >= ResendCooldown)
                {
                    _lastIssuedAt.TryRemove(key, out _);
                }
            }

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            _entries[phoneNumber] = new Entry(Hash(code), now + CodeLifetime, 0);
            _lastIssuedAt[phoneNumber] = now;
            return code;
        }
    }

    /// <summary>Used when the SMS couldn't be sent, so the cooldown doesn't block a retry.</summary>
    public void Revoke(string phoneNumber)
    {
        lock (_gate)
        {
            _entries.TryRemove(phoneNumber, out _);
            _lastIssuedAt.TryRemove(phoneNumber, out _);
        }
    }

    /// <summary>True once per issued code. Expired codes and too many wrong guesses burn the code.</summary>
    public bool TryConsume(string phoneNumber, string code)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (!_entries.TryGetValue(phoneNumber, out var entry))
            {
                return false;
            }

            if (entry.ExpiresAt <= now || entry.Attempts >= MaxAttempts)
            {
                _entries.TryRemove(phoneNumber, out _);
                return false;
            }

            if (CryptographicOperations.FixedTimeEquals(entry.CodeHash, Hash(code.Trim())))
            {
                _entries.TryRemove(phoneNumber, out _);
                return true;
            }

            _entries[phoneNumber] = entry with { Attempts = entry.Attempts + 1 };
            return false;
        }
    }

    private static byte[] Hash(string code) => SHA256.HashData(Encoding.UTF8.GetBytes(code));
}
