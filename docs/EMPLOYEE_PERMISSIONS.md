# Employee permissions (Workshop OS 3.0)

Roles are permission sets — not account names. Every employee has a personal account.

## Default roles

| Role | Typical access |
| --- | --- |
| **Owner** | Full shop: people, pricing, Square, backups, reports, refunds |
| **Admin** | People, pricing, Square, inventory, quotes, POS (delegated admin) |
| **Manager** | Floor operations, reports, refunds, expenses, stock, quotes — not pricing/users/backup |
| **Front Counter** (`counter`) | Customers, quotes, intake, POS, payments, pickup — not wholesale/profit by default |
| **Technician** | Assigned repairs, notes, parts requests, QC — not financial reports/refunds |
| **Inventory** | Stock, adjustments, quotes view — limited financial |
| **Accounts** | Reports, expenses, refunds — limited workshop floor |
| **Trainee** | Restricted tickets/quotes/inventory view; sensitive actions need approval |

Exact grants live in `packages/domain/src/access.ts` and are enforced on the server. Hiding a button is never the security boundary.

## Resolution rules

1. Role grants apply first.
2. Explicit employee-level denials override role grants.
3. Financial limits use the most restrictive applicable limit unless an authorised override exists.
4. The final active owner account cannot be deleted or stripped of essential permissions.
5. Managers cannot grant permissions beyond their delegated authority.
6. Role preview must not mutate the owner’s real permissions or bypass API checks.

## Sensitive permissions (examples)

- `users.manage` — employees, roles, resets
- `pricing.manage` — markups, catalogue labour
- `reports.view` — financial dashboards
- `refunds.manage` — refunds + approval decisions
- `backup.manage` — backup/restore
- `square.manage` — payment provider config
- `stock.adjust` — inventory quantity changes
- `payments.take` / `pos.sell` — taking money

## Account setup

New employees receive a one-time temporary password (shown once). They must set a permanent password (and optional PIN) before normal use. Owner password reset revokes sessions and disables PIN until setup completes.
