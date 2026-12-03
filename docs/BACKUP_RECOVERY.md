# Backup and recovery

## What gets backed up

Workshop OS can create backups of:

- Database contents (Postgres / embedded PGlite data directory)
- Relevant uploaded photos and documents (when configured)
- Shop configuration settings

Encrypted external destinations and scheduled copies are owner-controlled under **Settings → Backups & Recovery**.

## Automatic schedule

Configure interval hours and optional copy path via the backup schedule API / Settings UI. Failures raise staff notifications (`backup` kind).

## Manual backup

Owners with `backup.manage` can trigger a backup on demand. Record the backup id and verify the artifact exists on disk or the external destination.

## Restoration

1. Create a fresh verified backup of the current production data first.
2. Restore only with owner authorisation.
3. Prefer restoring into an isolated test environment before touching production.
4. After restore, verify login, a sample repair, inventory counts, and a sample payment record.

A backup must **not** be described as successfully recoverable until restoration has been tested.

## Disaster recovery outline

1. Provision a replacement host (Docker compose or Linux install script).
2. Restore the latest verified backup into the data volume.
3. Restore workstation configs (printers/Square pairing) from notes — hardware bindings are per PC.
4. Rotate integration tokens if the incident involved credential exposure.
5. Confirm Square sandbox vs production mode before taking live payments.

## Unverified in this environment

End-to-end restore onto production-class hardware and external encrypted destinations still require TechBench NQ verification.
