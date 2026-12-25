using System.Collections.Concurrent;
using System.IO;

namespace WwanDesk.Services;

public sealed class DiagnosticLog
{
    private readonly ConcurrentQueue<string> _entries = new();
    private readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WwanDesk", "logs", "wwandesk.log");
    public event Action<string>? EntryAdded;
    public string PathName => _path;
    public IReadOnlyList<string> Snapshot() => _entries.ToArray();
    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);
    public void Error(string message, Exception? exception = null) => Write("ERROR", exception is null ? message : $"{message}: {exception}");
    private void Write(string level, string message)
    {
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] {message}";
        _entries.Enqueue(line);
        while (_entries.Count > 2000 && _entries.TryDequeue(out _)) { }
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
            File.AppendAllText(_path, line + Environment.NewLine);
        }
        catch { }
        EntryAdded?.Invoke(line);
    }
}
