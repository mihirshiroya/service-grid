# Domain rules

    Roles
     Role         Can                                                       Cannot

     Administr    Invite, roles, branding, policies, audit, all workflows   Disable the last admin (needs a second active
     ator                                                                   admin)

     Manager      Contacts, skills, attendance corrections, work orders,    Refunds, granting roles
                  dispatch, warehouses, operational reports, view
                  invoice readiness

     Technicia    Assigned visits and needed site details, attendance,      Bulk customer export, unrelated history, finance
     n            work records, consume allocated parts                     reports

     Accounta     Billing contacts, approved work summaries, invoices,      Edit job evidence or assignments
     nt           credits, payments, refunds, finance exports

     Ticket states
     New → Triaged → Scheduled → In progress → Resolved → Closed

      • Triage sets priority and skills. Booking sets Scheduled. Starting work sets In progress.
      • Resolved requires work notes and no outstanding visits.
      • Closed: manager, after review, independent of payment.
      • Waiting: needs reason, owner, review date. Booking a return visit sets Scheduled.
      • Canceling the last future visit returns unstarted work to Triaged.
      • Canceling a ticket: manager reason; releases bookings and reservations.
      • Reopening Resolved: manager reason; keep original deadlines and history.
      • Repeat issue after Closed: new linked ticket.

     Visit states
     Booked → En route → On site → Completed | Follow-up needed

      • Follow-up ends the visit and sets the ticket to Waiting.
      • A completed final visit proposes resolution (it does not resolve by itself).
      • No access or missing sign-off requires a reason.

     Booking
      • Half-open intervals [start, end). Adjacent bookings are legal when buffer is 0.
      • Skills must be valid through visit END. Also check area, shift, breaks, leave.
      • Ranking: earliest opening, then lowest booked minutes that day, then stable staff ID.
      • Failed reschedule keeps the old slot.

     SLA
      • First-response and resolution targets by priority and company calendar; snapshot at creation.
      • Both clocks start at intake and count business minutes. Waiting keeps counting by default.
      • First response = recorded human reply or connected call.
      • Warn owner at 80%, escalate to manager at breach; once per ticket per target.
      • Example: hours 09:00–17:00 weekdays, 2h target from Friday 16:30 is due Monday 10:30.

     Stock
      • available = on_hand − active reservations; always on_hand ≥ reserved ≥ 0.
      • Consume lowers reserved and on_hand together; billable exactly once.
      • Transfers post paired entries atomically. Held units cannot move.

      • Adjustments need a reason; reversals link to originals; billed returns go to finance.
      • Example: on hand 5; reserve 3 for A (available 2); request for 3 fails; consume 2, release 1 → on hand 3,
         reserved 0, billable 2.

     Invoices and money
      • One invoice may cover several visits. A work log or consumption is billed once.
      • Number unique per company + financial year + series + sequence.
      • Snapshot lines, tax rules, branding. Never edit; correct with a linked credit note.
      • CGST + SGST within a state, IGST across states; special cases go to finance review; unsupported
         treatments are blocked.
      • Balance = issued − credits − settled payments + successful refunds. Negative balance = customer
         credit.
      • Cumulative refunds ≤ settled amount less earlier returns. Pending refunds hold value.
      • Example: taxable 1,000 at 18% → 90 + 90 (local) or 180 IGST; total 1,180. Pay 500 + 680. Credit 118 and
         refund 118 → net receipts 1,062, due 0. Replaying a payment event changes nothing.

     Reports
      • Net billed = issued taxable − credited taxable, by document date, excluding GST.
      • Cash collected = settled payments − successful refunds, by settlement date.
      • Completion rate = resolved or closed / noncanceled tickets opened in period, at cutoff. Show open and
         canceled counts separately.
      • First-visit resolution = tickets resolved on first visit / tickets whose first visit ended in period; credit the
         first technician; flag reopened.
      • Technician view also shows completed visits and median on-site minutes.
      • SLA compliance = on-time / eligible deadlines due in period, including overdue open ones; exclude
         cancellations before deadline; use final resolution after reopening.
      • Zero denominator = "unavailable". Default range: company-local month to date.

     End-to-end scenario (must work at release)
     Manager logs a leaking AC at a customer's second site → dispatcher books a qualified technician → faulty
     valve found, return visit requested → warehouse reserves one valve on the same ticket → technician installs
     it and logs labour → manager verifies → finance issues ONE invoice for both visits and records a partial
     payment. History shows 1 ticket, 2 visits, 1 invoice.
