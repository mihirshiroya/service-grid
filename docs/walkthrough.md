# SG-1042 pilot walkthrough

Run the [demo](../README.md). The scripted path was exercised at 360 and 1280 pixels. These are sample handoffs for review. Exception branches below are discussion prompts, outside the clickable path.

1. The manager logs the leak at Lotus Dental’s second site, confirms the callback and triages for HVAC.
2. Dispatch books Asha on Monday. She travels, arrives and diagnoses a faulty valve. The visit ends after 30 minutes. The ticket waits for a manager review at 16:00.
3. Warehouse holds one valve. Dispatch books Tuesday against the original reference. Asha fits the valve, records 45 minutes and obtains sign-off.
4. The manager checks 75 minutes of work, resolves and closes. Finance issues INV-41 for both visits. The simulated ₹500 receipt leaves ₹680 of ₹1,180 due.

The reservation and invoice illustrate the eventual release. Pilot records part and quantity as free text without stock changes under D10. No stock ledger or financial system runs in the demo.

## Exception ownership for review

| Trigger | Proposed owner | Next action |
|---|---|---|
| Duplicate intake, wrong site or unknown contact | Manager | Verify customer and site before disclosing details or creating another record |
| Missing skill, leave, expired qualification or no slot | Dispatch manager | Find eligible cover and update customer |
| Concurrent booking or failed move | Dispatch manager | Keep old booking, refresh availability and rebook |
| Missed punch or late arrival | Manager | Confirm attendance and document correction |
| Emergency or SLA risk while waiting | Manager | Escalate, record human response and keep original deadlines |
| No access or customer cancellation | Dispatch manager | Record reason, review remaining bookings and holds under D07/D09 |
| Connection lost or stale edit | Technician | Retry same command after reconnect or reload and reconcile version |
| Diagnosis requires another visit | Technician | Document fault, owner and review date before leaving |
| Valve unavailable, damaged or returned | Warehouse manager | Check holds, arrange replacement and flag billed returns to finance |
| Missing evidence or sign-off | Technician | Record reason and refer to manager before review |
| Outstanding visit or incomplete work notes | Manager | Withhold resolution and request missing work |
| Repeat leak | Manager | Reopen with reason if resolved, link new ticket if closed |
| Failed notice or missing consent | Manager | Check channel permission and arrange permitted follow-up |
| Duplicate charge or uncertain GST | Accountant | Hold issue, verify source lines and seek tax review |
| Partial, duplicate or unmatched payment | Accountant | Reconcile settlement once and follow up remaining balance |
| Correction or refund after issue | Accountant | Link credit, check refund limits and preserve original invoice |
| Wrong-company visibility | Engineering | Stop affected workflow and investigate isolation immediately |

Pilot leads still need to confirm owners and approve the role matrix.
