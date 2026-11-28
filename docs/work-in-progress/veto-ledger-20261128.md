# VETO-01: First implementation increment

Base: upstream 1.0.400.0. This increment is intentionally not connected to the live repository, controller or deletion worker. It must not be deployed as a completed veto feature.

## Design
- One versioned JSON ledger containing both schedule states and veto history. Immutable records, detached read arrays, a single synchronous in-process lock, file flush and atomic rename before publishing changes. No debounced writer.
- Stable schedule ID and revision: stale worker claims are rejected. Cancelled/deleted records remain as history; a new schedule after cancellation gets a new ID.
- A veto is idempotent per user and revision. Multiple users may object, but the first veto blocks the whole schedule. Explicit administrator review resolves all open vetoes for that generation together; renewed deadlines create a new revision. This is a proposed UI/API behavior, not yet an approved final contract.
- Execution claims are persisted before side effects. Executing/Failed states cannot be automatically reclaimed after restart. Operator recovery and verified deletion outcome handling still need integration.
- The ledger requires one owner instance. Authorization is an API responsibility, not part of this domain class.
- File flush and atomic rename support process restart consistency; parent-directory fsync and power-loss guarantees remain to be addressed before claiming power-loss durability.

## Integration risks found
- RatingsRepository uses a debounced JSON writer with swallowed write failures.
- The controller has a second scheduling path when approving media deletion requests.
- The direct duplicate-removal endpoint is a separate destructive operation; its interaction with vetoes, including parent/child media scope, must be explicitly reviewed.
- Legacy files, reload/import/export paths and data backup/rollback must be integrated before replacing existing storage. Do not silently discard orphaned keep requests.
- Review stale frontend and legacy API behavior before enabling any new state.
- Archive authorization is not implemented.

## Verification
A standalone dependency-free .NET 9 console regression harness links the domain source directly:
```sh
dotnet run --project tests/VetoLedger.Tests/VetoLedger.Tests.csproj -c Release
dotnet build Jellyfin.Plugin.Ratings.csproj -c Release
```
Scenarios: restart, duplicate veto, expiry, blocked reschedule/cancel, review history, stale generation, execution recovery, concurrent claim/veto, failed write, corrupt ledger.

Not executed in the assistant environment: .NET SDK unavailable and direct GitHub network access unavailable. GitHub connector writes are possible. No live deployment, test pass or production behavior change claimed.

## CI and migration increment

Workflow 46142118882 at 7cb00c6: six regression scenarios passed, Release build succeeded (0 errors), JavaScript syntax check passed. Migration added subsequently: strict one-time import, retained legacy files, preserved repeated historical requests, orphaned requests block migration instead of being discarded. Migration tests added; results pending. Still not wired into runtime. Existing cancelled schedules do not reveal already erased requests. Legacy overdue schedules without keep requests retain their original deadline; rollout policy must be reviewed before activating the worker.

## Runtime integration increment

CI 46144755796: eight regression scenarios passed, build successful with zero errors. Runtime candidate replaces legacy schedule/keep request repository writes with ledger operations, claims each deletion before side effects, exports the ledger and excludes removal state from online backup import. The legacy KeepRequest route reports a suspension using the historical AutoCancelled field for compatibility. Runtime candidate is not approved for deployment: admin review routes, UI, permissions and duplicate/parent-child removal review remain incomplete. Online backup import deliberately leaves removal state unchanged; offline recovery procedure still required. CI pending for this increment.

## Administrative API increment

Runtime CI 46145022923 at 123a523 succeeded. Added identified-user own-history and administrator open/resolved/all history endpoints; explicit review decision by veto ID and revision. KeepRequest accepts optional comment, schedule ID and revision as query parameters (legacy no-body callers remain accepted); scheduled list and submissions apply Jellyfin library visibility. Admin approval of normal deletion requests now returns conflict on vetoed schedules. No API keys without an identified user for new review endpoints. UI, deletion scope interactions, runtime authorization integration tests and recovery remain open. No deployment approval.

## UI increment

The leaving list retains vetoed entries, removes threshold counts, accepts optional comments and submits generation identity. Admin review/history is available in the existing media management list, own history in leaving list. Poster and detail labels show suspended rather than an active countdown. Configuration displays a fixed veto threshold of one. German and English labels provided, other languages fall back to English. Native prompt for user comment and dialog for history/review are provisional UI choices, subject to browser/live review. CI and live validation pending. No deployment.

## Removal scope and durability increment

UI CI 46145482814 succeeded. Added Linux directory fsync after atomic replacement, a migration initialization marker, and a write-uncertain latch for failed directory sync. Both plugin-owned scheduled and duplicate removals now use the ledger lock across overlap check and deletion. Overlaps are conservatively detected by item identity, parent chains and lexical path containment; all other live schedules block overlap, not only vetoes. Missing protected items block classification. This does not cover native Jellyfin deletion, external filesystem changes, symlink/hardlink aliases or all alternate media versions. Those limitations must be reviewed before release. Missing scheduled library item is no longer treated as successful physical removal. New tests cover missing ledger after migration and overlap logic. CI pending. No deployment.

## Rollout gate

Added EnableScheduledRemovalExecution, default false even for existing XML configurations lacking the field. Scheduling, veto and review remain usable with the worker disabled. The setting does not disable explicitly requested duplicate removal; do not use that feature during initial acceptance. Admin/RemovalSchedules exposes all schedule states, including failed and executing, and the execution flag. CI uploads the exact candidate DLL named by commit SHA, not a release. Offline recovery/rollback and isolated acceptance procedure added. No native service changes made.

## Isolated acceptance automation

CI 46145762653 at 3bea587: ten regression scenarios passed; build succeeded with zero errors; JavaScript syntax passed; candidate artifact 15263956097 uploaded. Added separate GitHub-hosted integration workflow with fresh Jellyfin 10.11.11, synthetic read-only media, loopback binding and real admin/viewer sessions. It tests scheduling, veto, authorization, duplicate rejection, restart, stale revisions and explicit decisions. This first integration suite intentionally keeps physical execution disabled and does not test browser interactions or actual deletion. Workflow results pending; startup/API assumptions must be verified against the actual runner. No production access.

## Live API acceptance and physical test extension

Run 46146575392 at 2c47d23 passed actual Jellyfin 10.11.11 startup, identified-user permissions, veto/idempotency/conflict checks, restart, decisions and history; read-only synthetic file retained. The earlier failures were workflow context and premature HTTP readiness, corrected in dc9f944 and 2c47d23. Added separate physical test phase using two extra synthetic films. With the disposable container stopped, only the two test deadlines are aged in its ledger and worker execution enabled in its XML. The container is recreated with writable synthetic media, then actual worker state and host-side file existence are checked independently. This fixture mutation is CI-only; never use it on production. Results pending. Browser acceptance still outstanding.

## Physical acceptance evidence

Run 46147143523 failed only in offline fixture matching (GUID representation); API and restart steps passed. Fix 55aaf5e normalized UUIDs and checked IDs, titles and states. At 55aaf5ee7ad6588ad0c758bb6fa06518fe8fac29, fork validation 46148635147 and integration 46148635126 both succeeded. Actual host-side tests: RatingsProtected.mp4 exists and is nonempty (overdue open veto), RatingsDisposable.mp4 absent (eligible overdue schedule, ledger Deleted), RatingsSynthetic.mp4 exists and is nonempty (cancelled schedule). Candidate artifact 15264473697, ZIP SHA256 e33621fbb294902c074399d3fe50dd9ffe1a66e13c999537753dd9d3dd452cee. Browser acceptance, native Jellyfin deletion boundaries, alternate versions/links and recovery remain limitations. No production deployment.

## Browser review and design revision

Operator preview on NAS initially crashed with Jellyfin stack overflow in OfficialRatingForComparison while monitoring /config. Fresh isolated config with correct /media selection and monitoring disabled resolved the observed issue. No plugin change for that crash. Operator screenshots show scheduled poster labels, successful viewer veto, suspended status, own repeat veto disabled and admin review displaying identity/comment/time. Admin save via UI not yet evidenced. Reworked veto UI: scoped dark dialog and buttons, optional comment dialog replacing browser prompt, amber status, own submitted indicator, open reviews first, explicit decision selection, normalized GUID badge lookups and stale Netflix badge cleanup. Veto text honors explicitly saved plugin locale, otherwise HTML document language with plugin fallback. Existing non-veto translations unchanged. Native confirm remains for administrative decisions. CI and visual re-review pending. No production deployment.

## Browser review at 2ab67eb and date semantics

Operator screenshots confirm dark dialog, German veto text, successful administrative cancellation, and resolved decision visible in both histories. Attempted postponement to 26 Nov 2026 from 28 Nov was correctly rejected but the generic toast was obscured. Added local datetime minimum and inline errors inside dialog, and backend distinction between Postpone (strictly after original deadline and now) and Reschedule (any future date). Added domain and real API regression cases for rejected past/equal/earlier dates and preserved open state. Design choice: keep Reschedule available for deliberately earlier future dates. Repository on NAS is ~/Gitzeug/jellyfin-plugin-ratings, SSH alias nas. No production changes. CI and repeat visual date test pending.

## Functional preview acceptance complete

At f25d2b7ac3e24db3875d0a28b8bd82bebe68977d, workflows 46170855115 and 46170855123 succeeded. NAS local build with .NET 9.0.321 and Node 22: 11 domain tests passed, 951 compiler warnings, zero errors. Preview DLL replaced successfully, production Jellyfin remained active. Operator confirmed the final browser checklist with 'Passt' on 2026-11-28, including the updated date dialog and postponement workflow. This is operator acceptance of the isolated preview, not independent browser automation or production approval. Existing removal scope/recovery limits remain. NAS clone ~/Gitzeug/jellyfin-plugin-ratings; SSH alias nas. Next feature QUALITY-01. Keep the accepted VETO-01 source commit as candidate baseline.
