# Ticket and visit transitions for review

Manager includes an administrator acting in that capacity. Technician means the assigned lead. Pending rows illustrate decisions and grant no permission. Every accepted change checks membership and version, records actor and time, and commits audit and outbox together. A repeated command returns its original result.

## Ticket

| From | To | Actor | Requires | Effect |
|---|---|---|---|---|
| None | New | Manager | Customer, site and issue | Assign reference, snapshot deadlines and start both clocks |
| New | Triaged | Manager | Priority and skills | Enter dispatch queue |
| Triaged or Waiting | Scheduled | Manager | Valid booking | Attach visit, preserve deadlines |
| Scheduled | In progress | Technician | Work starts on site | Record start |
| In progress | Waiting | Technician | Reason, owner and review date | Retain clocks and queue review |
| Waiting | In progress | Manager or technician | Resume note | Resume without new booking |
| Scheduled | Triaged | Manager | Last future visit canceled before work starts | Return to queue |
| In progress | Resolved | Manager proposed | Notes, final review and no open visits | Record resolution time |
| Resolved | Closed | Manager | Review complete | Retain history regardless of payment |
| Resolved | Triaged | Manager | Reason | Preserve history and original deadlines |
| Closed | Closed | Manager | Repeat issue | Create linked New ticket |
| Before resolution | Canceled | Manager | Reason | Release bookings and holds, final |

## Visit

| From | To | Actor | Requires | Effect |
|---|---|---|---|---|
| None | Booked | Manager | Skill valid through end, area, shift, no break, leave or buffered overlap | Reserve slot and schedule ticket |
| Booked | Booked | Manager | Revalidate new slot | Replace atomically or retain old slot |
| Booked | En route | Technician | Assigned visit | Timestamp departure |
| En route | On site | Technician | Arrival | Timestamp arrival and start work when ready |
| On site | Follow-up needed | Technician | Work record, reason, owner and review date | End visit and set Waiting |
| On site | Completed | Technician | Summary, labour, parts and sign-off or exception reason | End visit and propose resolution if final |
| Booked | Canceled | Manager | Booking exists | Free slot and check remaining visits |
| En route or On site proposed | No access | Technician | Reason | Refer to manager for rebooking |

Pilot leads must confirm the exact start trigger, who accepts a resolution proposal, and the ticket outcome after no access or cancellation of a return visit. Until then the prototype uses arrival, manager review and manual escalation as examples.
