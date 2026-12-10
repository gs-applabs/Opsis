# Legacy Registry Cleanup — OPSIS 3.6.0.3750 development

One owner: OpsisRecoveryHub. Explicit, non-elevated, original desktop user only; no automatic deletion at startup, install or uninstall. Initial supported scope: duplicate HKCU Run aliases MotionDesk Studio and Opsis - Desktop Customization whose REG_SZ payload exactly equals the existing canonical Opsis startup command for the running Opsis.exe. Missing canonical entry, foreign paths or differing arguments are never cleaned. No HKLM, Windows system settings, other applications, screensaver state, shell registrations or subtree deletion. Do not equate this narrow scope with full orphaned-registry cleanup.

From a non-elevated command prompt in the installed application directory:

1. `Opsis.exe --legacy-registry-preview` (read-only; inspect proposed values and approval SHA256).
2. `Opsis.exe --legacy-registry-cleanup <approval-sha256>` only after review. Refuses changed state. Publishes durable backup under RecoveryHub/LegacyRegistry before applying existing transactional registry writer. Record backup ID and digest printed before writes.
3. `Opsis.exe --legacy-registry-rollback <backup-id> <sha256>` explicitly restores only those exact aliases, provided the same user and canonical command still match. Refuses overwritten values; retry-safe. Pending files are not replayed.

This mechanism never executes registry commands. The backup digest is an integrity/approval binding, not a signature. Registry writes cannot be made atomic with external programs; use with other startup editors closed. Existing compare/write/readback and reverse-on-failure remain the single owner. Disposable HKCU smoke tests exercise preview, external change, scoped deletion, rollback and canonical absence. Physical/manual UI acceptance and broader verified ownership policies remain open. No release promotion.

The existing Recovery & safety page now offers preview/confirmation and rollback dialogs using the same RecoveryHub API. The rollback dialog requires the recorded ID and digest, not a user-selected arbitrary file. No automatic cleanup. Greek/English UI uses existing StudioText; all-language visual acceptance remains pending.

NEXT-25 extends the supported historical aliases to the exact quoted current executable with no arguments, while canonical Opsis must still be the current `--background` command. No unquoted paths, additional arguments, other executables or REG_EXPAND_SZ are admitted. Before preview/cleanup, both current-user StartupApproved Run and Run32 are read; disabled or unknown canonical approval blocks cleanup. Approval metadata is never modified. The shared transaction now rechecks the canonical command before each scoped write. Rollback retains original typed alias data and refuses external changes; no concurrent Registry editor can be made fully atomic.
