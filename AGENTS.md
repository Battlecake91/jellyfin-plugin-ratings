# AGENTS.md

## Scope and baseline
- These rules apply throughout this repository. Read applicable nested AGENTS.md files before changing code.
- Maintain this fork independently of Backup-Cockpit. Do not modify that repository as part of work here; document integration contracts instead.
- Initial baseline: upstream K3ntas/jellyfin-plugin-ratings v1.0.400.0, commit 9870d3f0837827fa7ec206f5889bffd2aced9e2b; target Jellyfin 10.11.11 on native Ubuntu 24.04, .NET 9.
- Preserve the existing plugin identity, configuration, data, and unrelated features. Avoid unrelated refactoring and dependency updates.

## Workflow
- Work on separate feature branches; do not directly change main or merge without explicit approval.
- Inspect the exact source and existing documentation before implementation. Keep changes focused and commits coherent.
- Record design decisions, progress, test evidence, open issues and deployment status in docs/work-in-progress/. Keep stable architecture and API contracts documented separately.
- Work autonomously until an actual operator action or consequential unresolved design decision is needed. Never claim tests, deployment or live acceptance that have not occurred.
- Never use shell commands that terminate the operator's SSH session on failure (including `|| exit` or enabling shell errexit/pipefail in the interactive session). Use explicit conditional checks and safe command grouping.

## Media management and integration
- Ratings remains authoritative for deletion schedules and vetoes. Do not create a second authoritative veto store in Backup-Cockpit.
- One veto blocks scheduled deletion pending explicit administrative review; no voting threshold. Preserve durable history across rescheduling, restarts and media removal.
- Authenticate through Jellyfin; derive identity and administrator privileges server-side. Never trust client-supplied identity.
- Preserve existing API routes and compatible response fields where practical; document intentional semantic changes and migration requirements.
- Serialize competing veto, administrative and deletion transitions. A successful veto must be durable and prevent scheduled deletion; never report success for a deletion already irrevocably started.
- Do not allow ordinary rescheduling or an expired deadline to silently bypass an open veto.
- Preserve an extension point for future explicit archival authorization. For archival operations, missing or failed external approval must not authorize removal. Full archive integration is out of scope until separately agreed.

## Tests and data
- Add regression coverage for state transitions, authorization, persistence, restart, legacy migration, concurrent veto/deletion and failure paths.
- Use synthetic media and isolated data directories for destructive tests; never test deletion on productive media.
- Preserve existing configuration and stored data. Migrations must be versioned, repeatable or safely resumable, and documented with backup and rollback requirements.
- Verify build and tests against the intended Jellyfin compatibility baseline; report exact commands, results and limitations.

## Deployment
- Production deployment requires explicit operator approval after review and isolated validation.
- Back up the installed DLL/plugin directory, configuration and plugin data before replacement; document exact restoration procedure, including data-format compatibility.
- Existing installation: /var/lib/jellyfin/plugins/Ratings_1.0.400.0/; configuration: /var/lib/jellyfin/plugins/configurations/Jellyfin.Plugin.Ratings.xml. Verify actual paths before use.
- Do not restart production Jellyfin or alter productive media without explicit authorization.
- Record deployed commit, plugin version and live acceptance separately from build/test status.

## Integration handover
- Document repository, branch, commit, version, API methods/routes, authorization, JSON examples, statuses, transitions, errors, compatibility, configuration, tests, limitations and future archive approval considerations.
- Do not treat proposed contracts as implemented until verified against the code.
