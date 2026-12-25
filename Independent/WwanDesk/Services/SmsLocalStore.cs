using System.IO;
using System.Text.Json;
using WwanDesk.Models;

namespace WwanDesk.Services;

/// <summary>Small local JSON store; writes are serialized and committed with an atomic file replacement.</summary>
public sealed class SmsLocalStore
{
    private readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WwanDesk", "messages.json");
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public async Task<IReadOnlyList<SmsMessage>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try { return await ReadUnsafeAsync(cancellationToken); }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(SmsMessage message, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = (await ReadUnsafeAsync(cancellationToken)).ToDictionary(x => x.Id, StringComparer.Ordinal);
            items[message.Id] = message;
            await WriteUnsafeAsync(items.Values.OrderByDescending(x => x.Timestamp).ToList(), cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            var remaining = items.Where(x => x.Id != id).ToList();
            if (remaining.Count != items.Count)
                await WriteUnsafeAsync(remaining, cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task MarkReadAsync(string id, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            var index = items.FindIndex(x => x.Id == id);
            if (index < 0 || items[index].State != SmsReadState.Unread) return;
            items[index] = items[index] with { State = SmsReadState.Read };
            await WriteUnsafeAsync(items, cancellationToken);
        }
        finally { _gate.Release(); }
    }

    private async Task<List<SmsMessage>> ReadUnsafeAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path)) return new List<SmsMessage>();
        await using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        return await JsonSerializer.DeserializeAsync<List<SmsMessage>>(stream, Options, cancellationToken) ?? new List<SmsMessage>();
    }

    private async Task WriteUnsafeAsync(List<SmsMessage> messages, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        var temp = _path + ".tmp";
        await using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            await JsonSerializer.SerializeAsync(stream, messages, Options, cancellationToken);
        if (File.Exists(_path)) File.Replace(temp, _path, _path + ".bak", ignoreMetadataErrors: true);
        else File.Move(temp, _path);
    }
}
