# Decisions

    The agent must not treat a proposed default as approved. Fill in "Answer".

     To confirm before development (from the PRD)
     ID             Question                                 Proposed default                                            Answer

     D01            Launch market and currency               India, INR   | Pending

     D02            GST registrations per company            One (more changes numbering, tax, warehouses)   | Pending

     D03            Mobile access                            Online only, safe retry   | Pending

     D04            Lead technicians per visit               One   | Pending

     Gaps found in the PRD
     ID        Question                                            Proposed default                                  Need     Answ
                                                                                                                     ed by    er

     D05       "Dispatcher" is described but is not one of         Dispatcher uses the Manager role                  Step 3   | Pending
               the four roles

     D06       State of a reopened Resolved ticket                 Triaged                                           Step 5   | Pending

     D07       Which states allow Canceled; is it final?           Any state before Resolved; final                  Step 5   | Pending

     D08       How does Waiting return to In progress              Manager or technician resumes, with note          Step 5   | Pending
               without a new booking?

     D09       Visit states for cancel and no access               Add Canceled and No access                        Step 7   | Pending

     D10       Parts on pilot visits, before inventory exists      Free-text part and quantity; no stock effect      Step 8   | Pending

     D11       Are SLA warnings and escalations in the             Deadlines and queues in pilot; automated          Step 5   | Pending
               pilot?                                              warnings in step 12

     D12       Manager alerts for emergencies/overdue in           In-app only                                       Step 8   | Pending
               pilot?

     D13       Can a technician create tickets or                  No                                                Step 5   | Pending
               customers?

     Providers and hosting
     ID             Question                                                                   Needed by                 Answer

     D14            OpenID Connect provider                                                    Step 3   | Pending

     D15            Email provider                                                             Step 8   | Pending

     D16            Azure data region, cost ceiling, backup retention                          Before provisioning   | Pending

     D17            WhatsApp Business and payment providers (start onboarding early)           Steps 11, 12   | Pending

     D18            Tax adviser approval: rounding, credit notes, invoice fields,              Step 11   | Pending
                    e-invoicing

     D19            Data retention and deletion rules                                          Step 14   | Pending
