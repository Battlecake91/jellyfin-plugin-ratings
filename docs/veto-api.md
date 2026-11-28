# Veto API (development contract, not released)

All routes use authenticated Jellyfin requests. Administrative review requires a real administrator account; a server API key without user identity is not sufficient. JSON property names use the server's normal serialization conventions; enum values are strings.

- GET /Ratings/ScheduledDeletions: active Scheduled and Vetoed entries, with state and revision; normal users see accessible items only. Legacy count/threshold fields remain transitional.
- POST /Ratings/KeepRequest/{itemId}?comment=...&scheduleId=...&revision=1: records a veto. Comment optional (max 2000 characters); schedule ID and revision optional as a pair for legacy clients, recommended for new ones. No body required. Success returns success, message, autoCancelled (legacy suspension indicator), state, vetoId, keepRequestCount.
- GET /Ratings/Vetoes/Mine: own history including resolved records.
- GET /Ratings/Vetoes?status=open|resolved|all: administrator history, defaults to open.
- POST /Ratings/Vetoes/{id}/Resolve: administrator decision for all open vetoes on the referenced schedule revision.

Example body:
```json
{"decision":"Postpone","revision":1,"newDeleteAt":"2027-02-01T18:00:00Z","comment":"Keep until next review"}
```

Decision values: Cancel (no new date), Postpone (strictly later than both the current time and the original deletion date), or Reschedule (any strictly future date, including earlier than the original date). Invalid dates return HTTP 400 without modifying the open review. Resolving renews the revision or cancels the schedule, preserving every veto. Open vetoes never expire automatically. HTTP 400 invalid input, 401 missing identity, 403 non-admin review, 404 unknown/inaccessible item or veto, 409 stale generation or incompatible state, 500 persistence/internal error. Existing scheduling and cancellation routes cannot silently override an open veto. Legacy cancellation must use explicit review when vetoed.

API and physical deletion acceptance passed in isolated Jellyfin 10.11.11 at 2ab67eb. The revised date semantics require a new CI run. Production approval, complete removal-scope coverage and recovery remain outstanding.
