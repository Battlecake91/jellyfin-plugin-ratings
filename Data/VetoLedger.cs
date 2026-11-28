using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.Ratings.Data
{
    /// <summary>Authoritative states of a scheduled removal.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<RemovalState>))]
    public enum RemovalState { Scheduled, Vetoed, Executing, Cancelled, Deleted, Failed }

    /// <summary>Explicit administrative disposition of an open review.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<VetoDecision>))]
    public enum VetoDecision { Cancel, Postpone, Reschedule }

    /// <summary>Immutable snapshot of one removal generation.</summary>
    public sealed record RemovalSchedule(
        Guid Id, Guid ItemId, string ItemTitle, string ItemType,
        Guid ScheduledByUserId, string ScheduledByUsername, DateTimeOffset ScheduledAt,
        DateTimeOffset DeleteAt, int Revision, RemovalState State);

    /// <summary>Historical veto including the disposition of its review.</summary>
    public sealed record VetoRecord(
        Guid Id, Guid ScheduleId, int Revision, Guid ItemId, string ItemTitle,
        Guid UserId, string Username, DateTimeOffset RequestedAt, DateTimeOffset OriginalDeleteAt,
        string? Comment, VetoDecision? Decision = null, Guid? AdministratorId = null,
        string? AdministratorName = null, DateTimeOffset? DecidedAt = null,
        string? AdministratorComment = null, DateTimeOffset? NewDeleteAt = null);

    /// <summary>A conflicting state or stale schedule generation.</summary>
    public sealed class RemovalConflictException : InvalidOperationException
    {
        public RemovalConflictException(string message) : base(message) { }
    }

    /// <summary>
    /// Single-process, synchronous transaction boundary for removal schedules and veto history.
    /// Deliberately independent of Jellyfin so concurrency and restart behavior can be tested.
    /// Only one instance may own a ledger file.
    /// </summary>
    public sealed class VetoLedger
    {
        private sealed record LedgerData(int Version, RemovalSchedule[] Schedules, VetoRecord[] Vetoes);
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
        private readonly object _gate = new();
        private readonly string _path;
        private LedgerData _data;
        private bool _writeUncertain;

        public VetoLedger(string path)
        {
            _path = Path.GetFullPath(path);
            _data = File.Exists(_path)
                ? JsonSerializer.Deserialize<LedgerData>(File.ReadAllText(_path), Options)
                    ?? throw new InvalidDataException("Empty veto ledger")
                : new LedgerData(1, Array.Empty<RemovalSchedule>(), Array.Empty<VetoRecord>());
            Validate(_data);
        }

        /// <summary>
        /// Open the authoritative ledger, or import the legacy files exactly once.
        /// Legacy files are retained untouched for inspection and rollback.
        /// </summary>
        public static VetoLedger OpenOrMigrate(string directory)
        {
            var path = Path.Combine(directory, "veto_ledger.json");
            var marker = Path.Combine(directory, "veto_ledger.initialized");
            if (!File.Exists(path) && File.Exists(marker))
                throw new InvalidDataException("Authoritative veto ledger missing; offline recovery required");
            var ledger = new VetoLedger(path);
            if (File.Exists(path))
            {
                EnsureMarker(marker);
                return ledger;
            }

            var schedules = ReadLegacy<LegacySchedule>(Path.Combine(directory, "scheduled_deletions.json"));
            var requests = ReadLegacy<LegacyKeepRequest>(Path.Combine(directory, "keep_requests.json"));
            if (schedules.Any(s => s.Id == Guid.Empty || s.ItemId == Guid.Empty)
                || schedules.GroupBy(s => s.ItemId).Any(g => g.Count() != 1)
                || requests.Any(v => v.Id == Guid.Empty || v.UserId == Guid.Empty
                    || !schedules.Any(s => s.ItemId == v.ItemId && !s.IsCancelled)))
                throw new InvalidDataException("Legacy deletion data requires manual reconciliation");

            var imported = schedules.Select(s => new RemovalSchedule(s.Id, s.ItemId,
                s.ItemTitle, s.ItemType, s.ScheduledByUserId, s.ScheduledByUsername,
                s.ScheduledAt, s.DeleteAt, 1, s.IsCancelled ? RemovalState.Cancelled
                    : requests.Any(v => v.ItemId == s.ItemId) ? RemovalState.Vetoed
                    : RemovalState.Scheduled)).ToArray();
            var vetoes = requests.Select(v =>
            {
                var s = imported.Single(x => x.ItemId == v.ItemId);
                return new VetoRecord(v.Id, s.Id, 1, s.ItemId, s.ItemTitle, v.UserId,
                    v.Username, v.RequestedAt, s.DeleteAt, null);
            }).ToArray();
            // Legacy requests could be repeated daily. Preserve every historical record,
            // but return an existing record on subsequent submissions in this revision.
            ledger.Commit(new LedgerData(1, imported, vetoes));
            EnsureMarker(marker);
            return ledger;
        }

        private static void EnsureMarker(string marker)
        {
            if (File.Exists(marker)) return;
            using (var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(1);
                stream.Flush(flushToDisk: true);
            }
            SyncDirectory(Path.GetDirectoryName(marker)!);
        }

        private static T[] ReadLegacy<T>(string path)
        {
            if (!File.Exists(path)) return Array.Empty<T>();
            return JsonSerializer.Deserialize<T[]>(File.ReadAllText(path), Options)
                ?? throw new InvalidDataException("Empty legacy data: " + path);
        }

        private sealed record LegacySchedule(Guid Id, Guid ItemId, string ItemTitle,
            string ItemType, Guid ScheduledByUserId, string ScheduledByUsername,
            DateTimeOffset ScheduledAt, DateTimeOffset DeleteAt, bool IsCancelled);
        private sealed record LegacyKeepRequest(Guid Id, Guid ItemId, Guid UserId,
            string Username, DateTimeOffset RequestedAt);

        public RemovalSchedule[] Schedules()
        {
            lock (_gate) return _data.Schedules.ToArray();
        }

        public VetoRecord[] Vetoes()
        {
            lock (_gate) return _data.Vetoes.ToArray();
        }

        public RemovalSchedule Schedule(Guid itemId, string title, string itemType,
            Guid actorId, string actorName, DateTimeOffset deleteAt, DateTimeOffset now)
        {
            lock (_gate)
            {
                if (itemId == Guid.Empty || actorId == Guid.Empty || deleteAt <= now)
                    throw new ArgumentException("Valid identities and a future deletion date are required");
                var existing = _data.Schedules.SingleOrDefault(s => s.ItemId == itemId && IsLive(s.State));
                if (existing != null && existing.State != RemovalState.Scheduled)
                    throw new RemovalConflictException("Existing removal requires explicit review or recovery");

                var next = existing == null
                    ? new RemovalSchedule(Guid.NewGuid(), itemId, title, itemType, actorId, actorName,
                        now, deleteAt, 1, RemovalState.Scheduled)
                    : existing with { ItemTitle = title, ItemType = itemType, ScheduledByUserId = actorId,
                        ScheduledByUsername = actorName, ScheduledAt = now, DeleteAt = deleteAt,
                        Revision = checked(existing.Revision + 1) };
                Commit(ReplaceSchedule(next));
                return next;
            }
        }

        public VetoRecord Submit(Guid scheduleId, int revision, Guid userId, string username,
            string? comment, DateTimeOffset now)
        {
            lock (_gate)
            {
                EnsureWritable();
                var schedule = Require(scheduleId, revision);
                if (schedule.State != RemovalState.Scheduled && schedule.State != RemovalState.Vetoed)
                    throw new RemovalConflictException("Removal is no longer eligible for veto");
                if (userId == Guid.Empty) throw new ArgumentException("User identity required");
                var existing = _data.Vetoes.FirstOrDefault(v => v.ScheduleId == scheduleId
                    && v.Revision == revision && v.UserId == userId && v.Decision == null);
                if (existing != null) return existing;
                var veto = new VetoRecord(Guid.NewGuid(), scheduleId, revision, schedule.ItemId,
                    schedule.ItemTitle, userId, username, now, schedule.DeleteAt, comment);
                Commit(ReplaceSchedule(schedule with { State = RemovalState.Vetoed }) with
                {
                    Vetoes = _data.Vetoes.Append(veto).ToArray()
                });
                return veto;
            }
        }

        public RemovalSchedule Resolve(Guid scheduleId, int revision, VetoDecision decision,
            Guid administratorId, string administratorName, string? comment,
            DateTimeOffset? newDeleteAt, DateTimeOffset now)
        {
            lock (_gate)
            {
                var schedule = Require(scheduleId, revision);
                if (schedule.State != RemovalState.Vetoed)
                    throw new RemovalConflictException("No open review");
                if (administratorId == Guid.Empty || !Enum.IsDefined(decision))
                    throw new ArgumentException("Valid administrator and decision required");
                if (decision == VetoDecision.Cancel ? newDeleteAt != null
                    : newDeleteAt == null || newDeleteAt.Value <= now)
                    throw new ArgumentException("A new future date is required only for a renewed removal");
                if (decision == VetoDecision.Postpone && newDeleteAt!.Value <= schedule.DeleteAt)
                    throw new ArgumentException("Postponement must be later than the original deletion date");

                // Resolve the complete review, not one user's objection in isolation.
                var vetoes = _data.Vetoes.Select(v => v.ScheduleId == scheduleId && v.Revision == revision
                    && v.Decision == null ? v with { Decision = decision, AdministratorId = administratorId,
                        AdministratorName = administratorName, DecidedAt = now,
                        AdministratorComment = comment, NewDeleteAt = newDeleteAt } : v).ToArray();
                var next = decision == VetoDecision.Cancel
                    ? schedule with { State = RemovalState.Cancelled }
                    : schedule with { State = RemovalState.Scheduled, DeleteAt = newDeleteAt!.Value,
                        ScheduledAt = now, ScheduledByUserId = administratorId,
                        ScheduledByUsername = administratorName, Revision = checked(revision + 1) };
                Commit(ReplaceSchedule(next) with { Vetoes = vetoes });
                return next;
            }
        }

        public RemovalSchedule Cancel(Guid scheduleId, int revision)
        {
            lock (_gate)
            {
                var schedule = Require(scheduleId, revision);
                if (schedule.State != RemovalState.Scheduled)
                    throw new RemovalConflictException("Use explicit review for vetoed removals; execution cannot be cancelled here");
                var next = schedule with { State = RemovalState.Cancelled };
                Commit(ReplaceSchedule(next));
                return next;
            }
        }

        /// <summary>Persist the irreversible execution claim before any media side effect.</summary>
        public bool TryClaim(Guid scheduleId, int revision, DateTimeOffset now)
        {
            lock (_gate)
            {
                var schedule = _data.Schedules.SingleOrDefault(s => s.Id == scheduleId);
                if (schedule == null || schedule.Revision != revision
                    || schedule.State != RemovalState.Scheduled || schedule.DeleteAt > now)
                    return false;
                Commit(ReplaceSchedule(schedule with { State = RemovalState.Executing }));
                return true;
            }
        }

        /// <summary>
        /// Run a plugin-owned direct deletion while no conflicting live removal exists.
        /// The same lock serializes veto submission and schedule changes with this operation.
        /// </summary>
        public void RunDirectRemoval(Func<Guid, bool> overlaps, Action remove)
        {
            lock (_gate)
            {
                EnsureWritable();
                if (_data.Schedules.Any(s => IsLive(s.State) && overlaps(s.ItemId)))
                    throw new RemovalConflictException("Overlapping removal must be resolved before direct deletion");
                remove();
            }
        }

        /// <summary>Claim and execute a scheduled removal with a current overlap check.</summary>
        public bool RunScheduledRemoval(Guid scheduleId, int revision, DateTimeOffset now,
            Func<Guid, bool> overlaps, Func<bool> remove)
        {
            lock (_gate)
            {
                EnsureWritable();
                if (_data.Schedules.Any(s => s.Id != scheduleId && IsLive(s.State) && overlaps(s.ItemId)))
                    return false;
                if (!TryClaim(scheduleId, revision, now)) return false;
                bool success;
                try { success = remove(); }
                catch
                {
                    Complete(scheduleId, revision, false);
                    throw;
                }
                Complete(scheduleId, revision, success);
                return true;
            }
        }

        public void Complete(Guid scheduleId, int revision, bool success)
        {
            lock (_gate)
            {
                var schedule = Require(scheduleId, revision);
                if (schedule.State != RemovalState.Executing)
                    throw new RemovalConflictException("No execution claim");
                Commit(ReplaceSchedule(schedule with { State = success ? RemovalState.Deleted : RemovalState.Failed }));
            }
        }

        private static bool IsLive(RemovalState state) =>
            state != RemovalState.Cancelled && state != RemovalState.Deleted;

        private RemovalSchedule Require(Guid id, int revision)
        {
            var schedule = _data.Schedules.SingleOrDefault(s => s.Id == id);
            if (schedule == null || schedule.Revision != revision)
                throw new RemovalConflictException("Unknown or stale removal generation");
            return schedule;
        }

        private LedgerData ReplaceSchedule(RemovalSchedule schedule) => _data with
        {
            Schedules = _data.Schedules.Where(s => s.Id != schedule.Id).Append(schedule).ToArray()
        };

        private static void Validate(LedgerData data)
        {
            if (data.Version != 1 || data.Schedules == null || data.Vetoes == null
                || data.Schedules.Any(s => s.Id == Guid.Empty || s.ItemId == Guid.Empty
                    || s.Revision < 1 || !Enum.IsDefined(s.State))
                || data.Schedules.Select(s => s.Id).Distinct().Count() != data.Schedules.Length
                || data.Schedules.Where(s => IsLive(s.State)).GroupBy(s => s.ItemId).Any(g => g.Count() > 1)
                || data.Vetoes.Select(v => v.Id).Distinct().Count() != data.Vetoes.Length)
                throw new InvalidDataException("Invalid veto ledger structure");

            foreach (var veto in data.Vetoes)
            {
                var schedule = data.Schedules.SingleOrDefault(s => s.Id == veto.ScheduleId);
                if (veto.Id == Guid.Empty || veto.UserId == Guid.Empty || schedule == null
                    || schedule.ItemId != veto.ItemId || veto.Revision < 1 || veto.Revision > schedule.Revision
                    || (veto.Decision == null && (schedule.State != RemovalState.Vetoed || veto.Revision != schedule.Revision))
                    || (veto.Decision != null && (!Enum.IsDefined(veto.Decision.Value)
                        || veto.AdministratorId == null || veto.DecidedAt == null)))
                    throw new InvalidDataException("Invalid veto relationship");
            }

            if (data.Schedules.Any(s => s.State == RemovalState.Vetoed
                && !data.Vetoes.Any(v => v.ScheduleId == s.Id && v.Revision == s.Revision && v.Decision == null)))
                throw new InvalidDataException("Vetoed removal has no open veto");
        }

        private void Commit(LedgerData next)
        {
            EnsureWritable();
            Validate(next);
            var temp = _path + ".tmp";
            // Flush file contents before rename and the containing directory afterwards on Linux.
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, next, Options);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, _path, overwrite: true);
            try { SyncDirectory(Path.GetDirectoryName(_path)!); }
            catch
            {
                // Rename succeeded but durability is uncertain. Block further mutations and
                // removal side effects until an operator checks the on-disk state.
                _writeUncertain = true;
                throw;
            }
            _data = next;
        }

        private void EnsureWritable()
        {
            if (_writeUncertain)
                throw new IOException("Veto ledger durability uncertain; restart after storage inspection");
        }

        // Linux deployment target: O_DIRECTORY = 0x10000, O_RDONLY = 0.
        // On other platforms file flush and atomic rename remain available, but directory
        // durability is not asserted. No silent fallback on Linux.
        private static void SyncDirectory(string directory)
        {
            if (!OperatingSystem.IsLinux()) return;
            int fd = OpenDirectory(directory, 0x10000);
            if (fd < 0) throw new IOException("Opening ledger directory failed: " + Marshal.GetLastPInvokeError());
            try
            {
                if (SyncFile(fd) != 0)
                    throw new IOException("Syncing ledger directory failed: " + Marshal.GetLastPInvokeError());
            }
            finally { CloseFile(fd); }
        }

        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        private static extern int OpenDirectory([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
        [DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
        private static extern int SyncFile(int fd);
        [DllImport("libc", EntryPoint = "close", SetLastError = true)]
        private static extern int CloseFile(int fd);
    }
}
