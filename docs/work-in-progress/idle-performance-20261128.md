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
