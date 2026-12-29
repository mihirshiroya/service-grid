# Dispatch planning research

A manager needs to find work, see who is already booked and offer a feasible time without losing the booking draft. These are findings from public code and the current ServiceGrid workflow. Pilot observations are still needed.

| Source | Observation | ServiceGrid choice |
|---|---|---|
| [OCA Field Service](https://github.com/OCA/field-service/tree/18.0) | Separate calendar, availability and skill modules cover different parts of planning. | Show booked minutes alongside staff. Keep eligibility, leave, skill expiry and buffers in the existing server availability query. |
| [FullCalendar list view](https://github.com/fullcalendar/fullcalendar/blob/v6.1.15/packages/list/src/ListView.tsx) | Events are split into day segments, sorted and presented with an empty state. | Offer an agenda for narrow displays. Clip overnight bookings to local days and count each visit once across the period. |
| [React Big Calendar agenda](https://github.com/jquense/react-big-calendar/blob/master/src/Agenda.js) | Users can select an event in a chronological list. | Open the same move form from either calendar layout, including keyboard selection. |

## Boundaries and verification

- [Board](../src/Api/Board.cs) returns booked visits overlapping the selected period and unresolved reassignment alerts from any date. Keep alerts visible across filters. Measure only visible booked service time, excluding travel and in-progress work. Never treat a low total as proof of availability.
- [Availability](../src/Api/CapacityRoutes.cs) returns free intervals, not appointment lengths. Compare the earliest and latest starts that fit each interval. Use elapsed minutes for duration and company time for display. Keep server order for equal starts and show exclusion reasons.
- No automatic booking, external calendar writes, exports or new permissions. Test the workflow with synthetic appointments including midnight boundaries, unavailable staff, conflicting saves and draft edits.
- During the pilot compare time to find a specific request and time to rebook after a conflict. Check for missed alerts and wrong-time bookings before claiming any improvement.
