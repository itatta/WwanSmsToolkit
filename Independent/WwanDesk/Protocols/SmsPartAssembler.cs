namespace WwanDesk.Protocols;

/// <summary>Collects multipart SMS parts in memory until all sequence numbers are present.</summary>
public sealed class SmsPartAssembler
{
    private readonly Dictionary<string, Bucket> _pending = new(StringComparer.Ordinal);
    private readonly TimeSpan _lifetime;
    public SmsPartAssembler(TimeSpan? lifetime = null) => _lifetime = lifetime ?? TimeSpan.FromHours(24);

    public string? Add(DecodedSms part)
    {
        Prune();
        if (part.PartCount <= 1 || part.ConcatenationReference is null) return part.Body;
        if (part.PartNumber < 1 || part.PartNumber > part.PartCount) return null;
        var key = $"{part.Sender}|{part.ConcatenationReference.Value:X2}|{part.PartCount}";
        if (!_pending.TryGetValue(key, out var bucket))
            _pending[key] = bucket = new Bucket(DateTimeOffset.UtcNow, part.PartCount);
        bucket.Parts[part.PartNumber] = part.Body;
        if (bucket.Parts.Count != bucket.Total) return null;
        var body = string.Concat(Enumerable.Range(1, bucket.Total).Select(i => bucket.Parts[i]));
        _pending.Remove(key);
        return body;
    }

    private void Prune()
    {
        var threshold = DateTimeOffset.UtcNow - _lifetime;
        foreach (var key in _pending.Where(pair => pair.Value.CreatedAt < threshold).Select(pair => pair.Key).ToArray())
            _pending.Remove(key);
    }

    private sealed class Bucket(DateTimeOffset createdAt, int total)
    {
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public int Total { get; } = total;
        public Dictionary<int, string> Parts { get; } = new();
    }
}
