using System.IO;

namespace SchoolIdManagementSystem.Services;

internal sealed class BoundedFileCache<T> where T : class
{
    private readonly int _capacity;
    private readonly object _gate = new();
    private readonly Dictionary<string, CacheEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private long _accessSequence;

    public BoundedFileCache(int capacity)
    {
        _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    public T GetOrLoad(string path, Func<string, T> loader)
    {
        var canonicalPath = Path.GetFullPath(path);
        lock (_gate)
        {
            var version = GetVersion(canonicalPath);
            if (_entries.TryGetValue(canonicalPath, out var existing) && existing.Version == version)
            {
                existing.LastAccess = ++_accessSequence;
                return existing.Value;
            }

            _entries.Remove(canonicalPath);
            var value = loader(canonicalPath);
            _entries[canonicalPath] = new CacheEntry(value, version, ++_accessSequence);
            EvictIfNeeded();
            return value;
        }
    }

    public void Invalidate(string path)
    {
        var canonicalPath = Path.GetFullPath(path);
        lock (_gate)
        {
            _entries.Remove(canonicalPath);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _accessSequence = 0;
        }
    }

    private void EvictIfNeeded()
    {
        while (_entries.Count > _capacity)
        {
            var leastRecentlyUsed = _entries.MinBy(pair => pair.Value.LastAccess);
            _entries.Remove(leastRecentlyUsed.Key);
        }
    }

    private static FileVersion GetVersion(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new FileNotFoundException("The cached file no longer exists.", path);
        }

        return new FileVersion(info.LastWriteTimeUtc.Ticks, info.Length);
    }

    private sealed class CacheEntry(T value, FileVersion version, long lastAccess)
    {
        public T Value { get; } = value;
        public FileVersion Version { get; } = version;
        public long LastAccess { get; set; } = lastAccess;
    }

    private readonly record struct FileVersion(long LastWriteTicks, long Length);
}
