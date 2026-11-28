using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Jellyfin.Plugin.Ratings.Data
{
    /// <summary>Persistent rolling catalogue of actual library additions, independent of popup delivery.</summary>
    public sealed class RecentMediaCatalog
    {
        public sealed record Entry(string Key, Guid ItemId, Guid SeriesId, string Type, DateTime AddedAt);
        private readonly object _gate = new();
        private readonly string _file;
        private readonly Dictionary<string, Entry> _entries;
        public RecentMediaCatalog(string file)
        {
            _file = file;
            _entries = File.Exists(file)
                ? (JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(file)) ?? throw new InvalidDataException("Invalid recent media catalogue")).ToDictionary(e => e.Key, StringComparer.Ordinal)
                : new Dictionary<string, Entry>(StringComparer.Ordinal);
        }

        public void Record(Entry entry)
        {
            lock (_gate)
            {
                if (_entries.ContainsKey(entry.Key)) return;
                var cutoff = DateTime.UtcNow.AddDays(-14);
                var next = _entries.Values.Where(e => e.AddedAt > cutoff).Append(entry).ToArray();
                var temp = _file + ".tmp";
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, next);
                    stream.Flush(true);
                }
                File.Move(temp, _file, true);
                _entries.Clear();
                foreach (var e in next) _entries.Add(e.Key, e);
            }
        }

        public Entry[] Snapshot(DateTime now, int days)
        {
            lock (_gate)
            {
                var cutoff = now.AddDays(-Math.Clamp(days, 1, 14));
                return _entries.Values.Where(e => e.AddedAt > cutoff && e.AddedAt <= now)
                    .OrderByDescending(e => e.AddedAt).ToArray();
            }
        }
    }
}
