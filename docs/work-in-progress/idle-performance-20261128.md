# PERF-02: Idle performance investigation

## Baseline and constraints

See TODO.md for operator measurements. They refer to upstream production, not a measured fork baseline. Preserve the existing API contracts, authorization, VETO-01 and archive integration. No production deployment or database modification for profiling. Do not infer SQLite query counts from the number of library-manager calls.

## Measurement plan

Capture 180-second windows with the same user/library/home page: focused idle, visible but unfocused, hidden, closed. Repeat at least three times, exclude startup/warmup. Measure process CPU seconds per elapsed second (one logical core = 100%), peak per second, request counts by route, HTTP duration and status. Browser DevTools HAR can correlate requests without changing server code; keep raw HAR private as it may contain tokens. Collect server-side timings and SQL traces only if needed, with redaction. Compare identical configuration except the isolated change. Test chat enabled/disabled separately. Use the production instance read-only for baseline; use isolated preview for functional checks; three synthetic films cannot reproduce production-scale SQL cost.

## Initial source findings

- Chat is config-gated at initialization but closeChatOnPageChange schedules BanStatus unconditionally; heartbeat and DM unread intervals lack tracked handles. DM unread does not pause when hidden.
- Notifications start can register duplicate timer and visibility listeners; stop only removes latest timer.
- Request badge and scheduled deletions poll without focus/visibility guards.
- BatchStats resolves each media ID separately via ILibraryManager.GetItemById; repository aggregation is in memory. SQL time and query count are not yet measured.
- Requests/DeletionRequests primarily return repository data, but authentication and library access may still hit Jellyfin DB. ScheduledDeletions checks user permissions and visible items; those checks must remain.
- No changes to runtime in this documentation commit.

## Acceptance

Zero chat background requests with chat disabled, no unnecessary periodic requests while hidden or unfocused, single timer per job, no concurrent duplicate calls, correct catch-up when active. Report measured endpoint timings and CPU before/after rather than claiming causality from static analysis. Keep physical deletion tests green and verify external integration before production approval.

## Polling implementation
Foreground scheduler for notification, request, latest badge, deletion badge and chat jobs. Chat navigation and background entry points gated; timer handles managed; popup notification interval 30s, requests 60s. User-change cleanup. Production samples included two clients (18 notifications each) and playback; duplicate notification frequency not proven. Build/browser verification pending. Native latest media query still present until next commit.

## Recent media implementation
Separate persistent 14-day acquisition feed records actual ItemAdded events after existing baseline, independent of popup configuration. No historical backfill yet. Browser uses feed only, with 60s memory cache scoped to server/user/token and single-flight fetch. Server resolves only recorded IDs in permission-scoped chunks, groups episodes, excludes removed items and configured paths. Existing LatestMedia and deletion endpoints unchanged. Build and acceptance pending. No production changes.

## NAS preview deployment and first idle sample (2026-11-28)

Operator built 88a2f6b locally: JavaScript syntax check, all 11 veto regression scenarios passed, Release build 0 errors / 966 warnings. Isolated container healthy, HTTP health successful, Ratings 1.0.400.0 loaded without errors in filtered startup logs. Built and installed DLL SHA256 both 2356d9571eb7876283818611bc12f8a65c7df997ae389d3b1cb16bf7c49cf4ca. Production Jellyfin remained active.

Operator browser screenshot shows 9 Ratings requests over approximately 170 s: five Notifications, two My, one RecentMediaFeed (15 ms), one ScheduledDeletions; all HTTP 200, 12–19 ms, no chat requests visible. 76 docker stats samples between 21:02:55 and 21:08:04: arithmetic mean 0.195%, median 0.04%, maximum sampled 2.97%, 67 samples below 0.1%, RAM approximately 281–293 MiB. These are intermittent container CPU samples, not integrated CPU time. Three known media keys only; not comparable to production-scale SQL costs. Separate focus/visibility phases not evidenced. No claims of complete PERF-01/PERF-02 acceptance. Next: verify actual new media ingestion, persistence after restart, UI and permission behavior, then controlled polling/production-scale comparison. No production changes.

## Recent media functional preview acceptance (2026-11-28)

On installed runtime 88a2f6b, operator verified read-only synthetic media mount, EnableChat=false, EnableScheduledRemovalExecution=false and notifications enabled. A new synthetic movie RatingsRecentTest-20261128-211352 was copied into the isolated library and scanned. Exactly one recent_media.json entry was written (item 157d01df-2fc8-aea8-ea12-b61a7c260fd0, AddedAt 20:14:26 UTC); the existing notification fired. Existing three titles were not re-added. Restart and repeat scan preserved catalogue SHA256 5beac01b1784ac8ff03b93d197a902ba61bf36dabc7798202eec473fd5e89498; four seen keys loaded. Operator confirmed Latest Media display, later screenshot showed the single new title. Four feed calls returned HTTP 200 in 15, 22, 17 and 19 ms. Test file moved to isolated test-fixtures outside the library. Initial UI still showed the title; subsequent Jellyfin log confirmed removal at 20:25:21 UTC and browser screenshot showed empty Latest Media, HTTP 200 in 15 ms. Exact cause of transient stale display not isolated; no additional filesystem checks introduced. Read-only SQL diagnostic failed due to missing Python hex() call and is not evidence. Production Jellyfin remained active during restart. Basic functional feed acceptance complete for synthetic movies; permission isolation, episodes, disabled notifications, controlled focus/visibility measurements and production-scale performance remain unverified. No production deployment approved.

## Visible-tab polling correction (2026-11-28)

At 5b749f2 operator confirmed readable quality button but missing global badge. Browser diagnostics: QualityRequests HTTP 200 with three requests, Support/Counts HTTP 200 with isAdmin=true and qualityOpen=2, ordinary and deletion queues empty. Page visible but document.hasFocus() false, polling inactive, quality snapshot undefined; repeated delayed manual update also blocked. Remove keyboard-focus requirement from shared polling predicate; keep hidden and signed-out suppression and existing intervals. This deliberately revises earlier unfocused-window suppression, including chat when enabled. No additional timers or queries introduced by this correction. Add predicate regression test. Badge aggregation and popup delivery still need live confirmation; CI pending. Earlier transient HTTP 503 errors observed during restart, final API calls successful. No production changes.

### Visible-tab correction: preview evidence

At runtime commit 6c5164a, CI runs 46191347471 and 46191347478 succeeded. Operator reported local JS quality notifications, polling visibility gate and quality detail entry tests passed; all 11 veto regression scenarios passed. Release build: 966 warnings, zero errors. Preview DLL replaced, container returned healthy, native production Jellyfin remained active. Operator confirmed the previously missing global request badge now appears. This confirms the visible-tab correction for the reported badge failure. New popup delivery, click-through, solved-count decrement and hidden-tab performance remain separate live acceptance items; no production deployment authorized.
