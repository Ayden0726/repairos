# Migrating to personal employee accounts (Workshop OS 3.0)

Workshop OS 3.0 requires every employee to use a **personal** account. Generic shared logins such as “Owner”, “Manager”, “Technician”, or “Front Counter” must not remain as day-to-day identities.

Historical repairs, quotes, payments, inventory movements, and audit rows keep their original `actor_id` / user foreign keys. Deactivating an old shared account does **not** delete that history.

## Goals

- Preserve attribution on every existing record.
- Do not silently grant extra permissions during migration.
- Issue temporary passwords (shown once); force password + optional PIN setup on first login.
- Keep at least one active owner with essential permissions.

## Before you start

1. Take a verified database backup (see `docs/BACKUP_RECOVERY.md`).
2. Confirm you can sign in as the current owner.
3. Note which shared accounts are still in daily use and who actually uses them.

## Recommended migration process

### 1. Inventory existing users

From **Settings → Employees & Access** (or `GET /api/users` / `GET /api/employees/v3`):

- List every active account, role, and last login.
- Flag generic display names / usernames (`owner`, `counter`, `tech1`, …).

### 2. Create personal accounts

For each real person:

1. **Add employee** with first name, last name, username, email (optional), roles, locations, and financial limits.
2. Copy the **temporary password** once (it is not stored in plaintext).
3. Give the temporary password to the employee out-of-band.
4. Have them complete first-login setup (permanent password + PIN if enabled) before they use production workflows.

Do **not** reuse the shared account password as the personal permanent password.

### 3. Map shared → personal without rewriting history

| Shared account | Action |
| --- | --- |
| Still needed for a short handover | Leave active until every person has their own login, then **deactivate**. |
| Owned by one person already | Rename to their real name / username if safe, or create a new personal account and deactivate the shared one. |
| Used by multiple people | Create one personal account per person; deactivate the shared login once all have signed in. |

**Do not** delete shared users. Deactivate them so historical attribution remains intact.

### 4. Permissions

- Assign roles explicitly on the new personal accounts.
- Do not copy “everything the shared counter account could do” without reviewing.
- Employee-level denials still override role grants.
- Protect the final active owner account from deactivation or loss of essential permissions.

### 5. Workstations and PIN login

- Re-authorise PIN login only on trusted workshop workstations.
- Clear remembered shared PIN users on each PC after migration (`LastPinUserId` / Prefer PIN settings).
- Prefer password + MFA for remote or owner admin access.

### 6. Verify

- [ ] Each active person can sign in with their personal username/email and permanent password.
- [ ] Temporary passwords no longer work after setup.
- [ ] Shared generic accounts are deactivated.
- [ ] Opening an old job still shows the historical employee name for past actions.
- [ ] Owner can reset password / PIN for a personal account without learning the new secret.
- [ ] Training mode (if used) is separate from production accounts.

## API helpers

- `POST /api/employees/v3` — create personal employee + temporary password.
- `POST /api/employees/v3/:id/reset-password` — owner reset (invalidates sessions + PIN until setup).
- `POST /api/employees/v3/:id/deactivate` / `reactivate` — access control without deleting history.
- `POST /api/auth/complete-setup` — mandatory first-login password (and optional PIN) change.

## Rollback

Restore the pre-migration database backup into an isolated environment first. Only restore over production with owner authorisation after confirming the backup integrity check.

## Unresolved / external verification

- Live Windows UI walkthrough of the employee wizard on each workstation.
- Optional directory sync (Azure AD / Google) is out of scope for 3.0.
