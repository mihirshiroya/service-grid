# Step 10: Warehouses and spare parts


Weeks: 11–12


Goal: Stock is always correct and traceable.


Requires: Step 9 gate


## Tasks

- [x] **S10-T1** SKU (unit, price, tax class, active) and warehouse; reorder threshold per warehouse.
- [x] **S10-T2** Counted opening receipts and receiving with supplier reference; reject duplicates and nonpositive quantities.
- [x] **S10-T3** Balance with check on_hand >= reserved >= 0; append-only movements; same transaction.
- [x] **S10-T4** Reservations on tickets, held through return visits; release on resolve/cancel; flag overdue holds.
- [x] **S10-T5** Consumption by assigned technician against a visit (POST /visits/{id}/consumptions).
- [x] **S10-T6** Returns, adjustments with reason, linked reversals, atomic transfers locking rows in stable order.
- [x] **S10-T7** Low-stock alert once until recovery.
- [x] **S10-T8** Nightly reconciliation; freeze mismatched SKU/warehouse and show the discrepancy.
- [x] **S10-T9** Company feature setting for the module; warehouse and technician UI.

## Required tests

- [x] **S10-V1** Five-valve example from DOMAIN_RULES.md.
- [x] **S10-V2** Simultaneous last-unit requests: one succeeds.
- [x] **S10-V3** Retried consumption counts once.

## Exit gate

- [ ] **S10-G1** [HUMAN] Ledger matches a physical count before technician consumption is enabled.

## Do not

- Overwrite a balance without a movement.
