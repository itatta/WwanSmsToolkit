namespace WwanDesk.Protocols;

public sealed record SmsAssembly(string Body, IReadOnlyList<uint> DeviceIndexes);

/// <summary>Collects multipart SMS parts in memory until all sequence numbers are present.</summary>
public sealed class SmsPartAssembler
{
    private readonly Dictionary<string, Bucket> _pending = new(StringComparer.Ordinal);
    private readonly TimeSpan _lifetime;
    public SmsPartAssembler(TimeSpan? lifetime = null) => _lifetime = lifetime ?? TimeSpan.FromHours(24);

    public string? Add(DecodedSms part) => AddCore(part, null)?.Body;

    public SmsAssembly? AddWithMetadata(DecodedSms part, uint deviceIndex) => AddCore(part, deviceIndex);

    private SmsAssembly? AddCore(DecodedSms part, uint? deviceIndex)
    {
        Prune();
        if (part.PartCount <= 1 || part.ConcatenationReference is null)
            return new SmsAssembly(part.Body, deviceIndex.HasValue ? new[] { deviceIndex.Value } : Array.Empty<uint>());
        if (part.PartNumber < 1 || part.PartNumber > part.PartCount) return null;
        var timestampKey = (part.SentAt?.ToUnixTimeSeconds() ?? 0) / 300; // five-minute bucket
        var key = $"{part.Sender}|{timestampKey}|{part.ConcatenationReference.Value:X2}|{part.PartCount}";
        if (!_pending.TryGetValue(key, out var bucket))
            _pending[key] = bucket = new Bucket(DateTimeOffset.UtcNow, part.PartCount);
        bucket.Parts[part.PartNumber] = new Part(part.Body, deviceIndex);
        if (bucket.Parts.Count != bucket.Total) return null;
        var body = string.Concat(Enumerable.Range(1, bucket.Total).Select(i => bucket.Parts[i].Body));
        var indexes = bucket.Parts.OrderBy(pair => pair.Key)
            .Where(pair => pair.Value.DeviceIndex.HasValue)
            .Select(pair => pair.Value.DeviceIndex!.Value).ToArray();
        _pending.Remove(key);
        return new SmsAssembly(body, indexes);
    }

    private void Prune()
    {
        var threshold = DateTimeOffset.UtcNow - _lifetime;
        foreach (var key in _pending.Where(pair => pair.Value.CreatedAt < threshold).Select(pair => pair.Key).ToArray())
            _pending.Remove(key);
    }

    private sealed record Part(string Body, uint? DeviceIndex);
    private sealed class Bucket(DateTimeOffset createdAt, int total)
    {
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public int Total { get; } = total;
        public Dictionary<int, Part> Parts { get; } = new();
    }
}
