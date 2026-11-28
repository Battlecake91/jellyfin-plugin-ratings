# Local browser acceptance (isolated)

Validated candidate: 55aaf5ee7ad6588ad0c758bb6fa06518fe8fac29.
Download ZIP from https://github.com/Battlecake91/jellyfin-plugin-ratings/actions/runs/46148635147/artifacts/15264473697 (GitHub login may be required).
ZIP SHA256: e33621fbb294902c074399d3fe50dd9ffe1a66e13c999537753dd9d3dd452cee.

Use a fresh Docker container on a nonproduction workstation or on the NAS with a loopback-only published port 18096. Mount only new dedicated directories for config, cache and synthetic media. Do not mount production data or use host networking. Use an SSH local tunnel for access from another computer. Keep physical execution disabled. This is a manual UI review, not a production deployment.

The test instance can be initialized through the usual Jellyfin startup wizard. Create a separate admin and normal viewer, add a Movies library with path /media, and scan. The injected Ratings web assets must load before UI testing; inspect browser console and network if they do not.

1. As admin, schedule the synthetic film for deletion in Ratings media management.
2. As viewer in another browser profile, open Latest Media / Leaving Soon. Submit a veto with a comment. Verify the suspended label and own history; no voting counter.
3. Verify poster and detail labels. Reload and check persistence.
4. As admin, open the scheduled media list, review the veto, check user/comment/date, postpone to a new date. Verify viewer sees the renewed schedule and can veto again.
5. Submit a second veto and cancel via explicit admin review. Check historical records after cancellation.
6. Check German labels, desktop/mobile layout and normal user inability to access administrative review.

Record screenshots and defects. Do not turn on physical deletion for this manual review. Remove only the named test container after acceptance; keep its data for diagnosis until no longer needed.
