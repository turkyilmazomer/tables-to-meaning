using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using OntologyPlayground.Application.Ports;

namespace OntologyPlayground.Infrastructure.Querying;

/// <summary>
/// The free-text quota in memory, per day (UTC). Client addresses are never kept: they are hashed with a key made at
/// random each day, so yesterday's hashes cannot be linked to today's. The counters start again when the process
/// restarts; for a single-instance demo that is acceptable (and documented).
/// </summary>
internal sealed class InMemoryQueryQuota(IOptions<QueryQuotaSettings> options, TimeProvider time) : IQueryQuota
{
    private const int SaltLength = 32;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _perClient = new(StringComparer.Ordinal);
    private DateOnly _day;
    private byte[] _salt = [];
    private int _total;

    public QuotaStatus Status(string clientAddress)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return new QuotaStatus(false, null, null);
        }

        lock (_lock)
        {
            Roll();
            var used = _perClient.GetValueOrDefault(Hash(clientAddress));
            var remaining = Math.Max(0, Math.Min(settings.PerIpPerDay - used, settings.GlobalPerDay - _total));
            return new QuotaStatus(true, remaining, settings.PerIpPerDay);
        }
    }

    public bool TryAcquire(string clientAddress)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return false;
        }

        lock (_lock)
        {
            Roll();
            var key = Hash(clientAddress);
            var used = _perClient.GetValueOrDefault(key);
            if (used >= settings.PerIpPerDay || _total >= settings.GlobalPerDay)
            {
                return false;
            }

            _perClient[key] = used + 1;
            _total++;
            return true;
        }
    }

    public void Release(string clientAddress)
    {
        lock (_lock)
        {
            Roll();
            var key = Hash(clientAddress);
            if (_perClient.TryGetValue(key, out var used) && used > 0)
            {
                _perClient[key] = used - 1;
                _total = Math.Max(0, _total - 1);
            }
        }
    }

    /// <summary>Starts a new day: counters cleared and a new hashing key.</summary>
    private void Roll()
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        if (today == _day && _salt.Length > 0)
        {
            return;
        }

        _day = today;
        _salt = RandomNumberGenerator.GetBytes(SaltLength);
        _perClient.Clear();
        _total = 0;
    }

    private string Hash(string clientAddress) => Convert.ToHexString(HMACSHA256.HashData(_salt, Encoding.UTF8.GetBytes(clientAddress)));
}
