# Veto ledger deployment and recovery checklist

Target: Jellyfin 10.11.11, Ubuntu 24.04. This is a candidate, not approval to deploy.

## Isolated acceptance
- Use a separate Jellyfin 10.11.11 instance with separate data, config, cache, logs, network port and synthetic media. Never mount the production media or data directory writable or reuse its service identity.
- Build or obtain the DLL for the exact successful fork-validation commit. Preserve plugin identity; do not publish an upstream-compatible update manifest for this private fork.
- Test clean startup, then a copy of legacy schedule and keep-request data referring only to synthetic media. Verify migration, history, restart, administrator/non-administrator visibility and HTTP errors using real Jellyfin sessions.
- With execution disabled, create a schedule, submit a veto, inspect user/admin history, resolve it with each decision, and confirm stale generation requests fail.
- Test two overlapping synthetic schedules (series and episode), direct duplicate removal rejection, and simultaneous veto and worker claim. Verify actual files remain present where expected.
- Enable scheduled execution only on the isolated instance. Verify an eligible unprotected synthetic file is removed, a vetoed file is retained, and failure/interrupted execution does not automatically retry. Check native Jellyfin logs and file existence independently of ledger state.
- Review UI in the browser, including own history, admin review, German labels, mobile and normal media management.
- Record exact commit, instance version, API results and media file evidence before requesting production approval.

## Production rollout (requires separate approval)
- Confirm actual plugin path, configuration and data directory; nominal paths are /var/lib/jellyfin/plugins/Ratings_1.0.400.0/, /var/lib/jellyfin/plugins/configurations/Jellyfin.Plugin.Ratings.xml and /var/lib/jellyfin/data/ratings/ (verify application DataPath; do not assume).
- Stop Jellyfin before copying/replacing plugin files or restoring data. Take a consistent timestamped backup of the entire plugin directory, XML, and ratings data. Preserve ownership, permissions, and hashes; include ledger and initialization marker if present.
- Install only the validated candidate DLL, retain existing plugin identity/configuration. Explicitly keep EnableScheduledRemovalExecution=false. Verify automatic upstream plugin updates cannot overwrite the private DLL.
- Start Jellyfin; verify plugin startup, migrated schedules/vetoes and no physical scheduled execution. Inspect GET /Ratings/Admin/RemovalSchedules as an administrator. Review every overdue schedule and unresolved conflict.
- Enable automatic deletion only after explicit separate approval and reconciliation. A setting change cannot undo a deletion already in progress.

## Offline recovery
- If veto_ledger.json is missing while veto_ledger.initialized exists, do not remove the marker to force migration. Stop Jellyfin; preserve the entire current ratings directory and logs. Restore a validated matching ledger from backup, with marker retained. Review changes since backup before allowing execution. Old scheduled_deletions.json and keep_requests.json are migration inputs, not current state.
- Failed and Executing entries require manual reconciliation of library and physical files; they are not automatically retried. Do not edit the ledger while Jellyfin runs. An offline repair utility and administrative recovery workflow are not yet provided; keep execution disabled and use a reviewed recovery plan for these entries.
- Online plugin backup export includes veto_ledger; online import deliberately does not restore deletion/veto state. Use offline recovery.
- Rollback to original plugin requires restoring matching original plugin files and configuration. The original plugin ignores the new ledger and cannot represent its veto semantics. Disable its media management before restart and reconcile every new or changed schedule and open veto; do not simply resume automatic deletion from stale legacy JSON. Preserve the new ledger separately for forward recovery. Restoring software does not restore removed media.

## Limits
Plugin-owned operations only. Native Jellyfin deletion and external filesystem actions are outside this lock. Scope detection uses IDs, parent chains and lexical paths, not a complete inventory of symlinks, hardlinks, alternate versions or every physical deletion target. Verify the actual isolated and production library layout; do not claim coverage of those cases. Linux file and directory fsync are used; actual power-loss behavior depends on filesystem/storage guarantees and has not been physically tested.
