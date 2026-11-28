using Jellyfin.Plugin.Ratings.Data;

var root = Path.Combine(Path.GetTempPath(), "ratings-veto-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var now = DateTimeOffset.UtcNow;
var admin = Guid.NewGuid();
var user = Guid.NewGuid();
int passed = 0;

void Check(bool value, string message)
{
    if (!value) throw new Exception(message);
}

void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}

RemovalSchedule Schedule(VetoLedger ledger) =>
    ledger.Schedule(Guid.NewGuid(), "Synthetic film", "Movie", admin, "admin", now.AddHours(1), now);

void Run(string name, Action<string> test)
{
    var path = Path.Combine(root, name + ".json");
    test(path);
    passed++;
    Console.WriteLine("PASS " + name);
}

try
{
    Run("persistent-veto", path =>
    {
        var ledger = new VetoLedger(path);
        var s = Schedule(ledger);
        var v = ledger.Submit(s.Id, s.Revision, user, "viewer", "Keep", now);
        Check(ledger.Submit(s.Id, s.Revision, user, "viewer", "duplicate", now).Id == v.Id, "duplicate veto");
        ledger = new VetoLedger(path);
        Check(ledger.Schedules().Single().State == RemovalState.Vetoed, "restart lost veto");
        Check(!ledger.TryClaim(s.Id, s.Revision, now.AddDays(30)), "expired veto allowed deletion");
        Throws<RemovalConflictException>(() => ledger.Schedule(s.ItemId, s.ItemTitle, s.ItemType, admin, "admin", now.AddDays(1), now));
        Throws<RemovalConflictException>(() => ledger.Cancel(s.Id, s.Revision));
        Check(ledger.Vetoes().Single().Comment == "Keep", "comment lost");
    });

    Run("review-history", path =>
    {
        var ledger = new VetoLedger(path);
        var s = Schedule(ledger);
        ledger.Submit(s.Id, s.Revision, user, "viewer", null, now);
        ledger.Submit(s.Id, s.Revision, Guid.NewGuid(), "second viewer", null, now);
        Throws<ArgumentException>(() => ledger.Resolve(s.Id, s.Revision, VetoDecision.Postpone, admin, "admin", null, now, now));
        var renewed = ledger.Resolve(s.Id, s.Revision, VetoDecision.Postpone, admin, "admin", "Later", now.AddDays(2), now);
        Check(!ledger.TryClaim(s.Id, s.Revision, now.AddDays(3)), "stale claim");
        Check(renewed.Revision == s.Revision + 1, "generation unchanged");
        ledger.Submit(renewed.Id, renewed.Revision, user, "viewer", null, now);
        ledger.Resolve(renewed.Id, renewed.Revision, VetoDecision.Cancel, admin, "admin", null, null, now);
        ledger = new VetoLedger(path);
        Check(ledger.Vetoes().Length == 3 && ledger.Vetoes().All(v => v.Decision != null), "history incomplete");
        Check(ledger.Schedules().Single().State == RemovalState.Cancelled, "cancel lost");
        var fresh = ledger.Schedule(s.ItemId, s.ItemTitle, s.ItemType, admin, "admin", now.AddDays(1), now);
        Check(fresh.Id != s.Id, "cancelled generation reused");
    });

    Run("decision-date-semantics", path =>
    {
        var ledger = new VetoLedger(path);
        var s = Schedule(ledger);
        ledger.Submit(s.Id, s.Revision, user, "viewer", null, now);
        foreach (var invalid in new[] { now.AddMinutes(-1), now.AddMinutes(30), s.DeleteAt })
            Throws<ArgumentException>(() => ledger.Resolve(s.Id, s.Revision, VetoDecision.Postpone, admin, "admin", null, invalid, now));
        Check(ledger.Schedules().Single().State == RemovalState.Vetoed && ledger.Vetoes().Single().Decision == null, "invalid decision changed state");
        var earlier = ledger.Resolve(s.Id, s.Revision, VetoDecision.Reschedule, admin, "admin", null, now.AddMinutes(30), now);
        Check(earlier.DeleteAt == now.AddMinutes(30) && earlier.Revision == s.Revision + 1, "explicit earlier reschedule rejected");
    });

    Run("execution-restart", path =>
    {
        var ledger = new VetoLedger(path);
        var s = Schedule(ledger);
        Check(ledger.TryClaim(s.Id, s.Revision, now.AddHours(2)), "claim rejected");
        ledger = new VetoLedger(path);
        Check(!ledger.TryClaim(s.Id, s.Revision, now.AddHours(3)), "automatic retry after restart");
        Throws<RemovalConflictException>(() => ledger.Submit(s.Id, s.Revision, user, "viewer", null, now));
        ledger.Complete(s.Id, s.Revision, false);
        Check(!ledger.TryClaim(s.Id, s.Revision, now.AddHours(3)), "failed deletion retried");
    });

    Run("concurrent-veto-claim", path =>
    {
        var ledger = new VetoLedger(path);
        for (int i = 0; i < 20; i++)
        {
            var s = Schedule(ledger);
            bool veto = false, claim = false;
            Parallel.Invoke(
                () => { try { ledger.Submit(s.Id, s.Revision, user, "viewer", null, now); veto = true; }
                        catch (RemovalConflictException) { } },
                () => { claim = ledger.TryClaim(s.Id, s.Revision, now.AddHours(2)); });
            Check(veto != claim, "both or neither competing operation succeeded");
        }
    });

    Run("failed-write", path =>
    {
        var ledger = new VetoLedger(path);
        var s = Schedule(ledger);
        Directory.CreateDirectory(path + ".tmp");
        try { ledger.Submit(s.Id, s.Revision, user, "viewer", null, now); throw new Exception("write incorrectly succeeded"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Check(ledger.Schedules().Single().State == RemovalState.Scheduled && ledger.Vetoes().Length == 0, "failed write published");
        Check(new VetoLedger(path).Vetoes().Length == 0, "failed write persisted");
    });

    Run("legacy-migration", path =>
    {
        var dir = path + ".dir";
        Directory.CreateDirectory(dir);
        var item = Guid.NewGuid();
        var id = Guid.NewGuid();
        var legacy = new[] { new { Id = id, ItemId = item, ItemTitle = "Legacy film",
            ItemType = "Movie", ScheduledByUserId = admin, ScheduledByUsername = "admin",
            ScheduledAt = now.AddDays(-2), DeleteAt = now.AddDays(-1), IsCancelled = false } };
        var requests = new[] {
            new { Id = Guid.NewGuid(), ItemId = item, UserId = user, Username = "viewer", RequestedAt = now.AddDays(-2) },
            new { Id = Guid.NewGuid(), ItemId = item, UserId = user, Username = "viewer", RequestedAt = now.AddDays(-1) }
        };
        var legacyPath = Path.Combine(dir, "scheduled_deletions.json");
        var json = System.Text.Json.JsonSerializer.Serialize(legacy);
        File.WriteAllText(legacyPath, json);
        File.WriteAllText(Path.Combine(dir, "keep_requests.json"), System.Text.Json.JsonSerializer.Serialize(requests));
        var ledger = VetoLedger.OpenOrMigrate(dir);
        Check(ledger.Schedules().Single().State == RemovalState.Vetoed, "legacy veto not blocking");
        Check(ledger.Vetoes().Length == 2, "legacy duplicates lost");
        Check(!ledger.TryClaim(id, 1, now), "overdue legacy veto ignored");
        ledger.Submit(id, 1, user, "viewer", null, now);
        Check(ledger.Vetoes().Length == 2, "legacy duplicate submission");
        Check(File.ReadAllText(legacyPath) == json, "legacy file modified");
        File.WriteAllText(legacyPath, "{");
        Check(VetoLedger.OpenOrMigrate(dir).Vetoes().Length == 2, "migration repeated");
    });

    Run("orphan-legacy-veto", path =>
    {
        var dir = path + ".dir";
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "keep_requests.json"),
            System.Text.Json.JsonSerializer.Serialize(new[] { new { Id = Guid.NewGuid(),
                ItemId = Guid.NewGuid(), UserId = user, Username = "viewer", RequestedAt = now } }));
        Throws<InvalidDataException>(() => VetoLedger.OpenOrMigrate(dir));
        Check(!File.Exists(Path.Combine(dir, "veto_ledger.json")), "partial migration published");
    });

    Run("missing-migrated-ledger", path =>
    {
        var dir = path + ".dir";
        Directory.CreateDirectory(dir);
        VetoLedger.OpenOrMigrate(dir);
        File.Delete(Path.Combine(dir, "veto_ledger.json"));
        Throws<InvalidDataException>(() => VetoLedger.OpenOrMigrate(dir));
    });

    Run("overlapping-removals", path =>
    {
        var ledger = new VetoLedger(path);
        var parent = Schedule(ledger);
        var child = Schedule(ledger);
        ledger.Submit(child.Id, child.Revision, user, "viewer", null, now);
        bool removed = false;
        Check(!ledger.RunScheduledRemoval(parent.Id, parent.Revision, now.AddDays(1),
            id => id == child.ItemId, () => { removed = true; return true; }), "overlapping veto bypassed");
        Throws<RemovalConflictException>(() => ledger.RunDirectRemoval(id => id == child.ItemId, () => removed = true));
        Check(!removed, "blocked removal performed side effects");
        ledger.Resolve(child.Id, child.Revision, VetoDecision.Cancel, admin, "admin", null, null, now);
        Check(ledger.RunScheduledRemoval(parent.Id, parent.Revision, now.AddDays(1),
            id => id == child.ItemId, () => { removed = true; return true; }), "resolved overlap blocked");
        Check(removed && ledger.Schedules().Single(s => s.Id == parent.Id).State == RemovalState.Deleted, "completion missing");
    });

    Run("corrupt-ledger", path =>
    {
        File.WriteAllText(path, "{");
        Throws<System.Text.Json.JsonException>(() => new VetoLedger(path));
    });

    Console.WriteLine($"{passed} regression scenarios passed");
}
finally
{
    Directory.Delete(root, recursive: true);
}
