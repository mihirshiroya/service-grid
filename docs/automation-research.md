# Field service automation research

The product comparisons below informed the implementation. They are desk research. Pilot interviews and measured savings remain outstanding.

| Observed pattern | ServiceGrid opportunity | Guardrail |
|---|---|---|
| [Frappe Helpdesk](https://github.com/frappe/helpdesk/tree/develop) combines SLA tracking, assignment rules and ticket timelines. | Search the active queue and expose priority and ownership without opening every ticket. | Keep the existing server queue and its deadline order. Label counts as loaded results. |
| [OCA Field Service](https://github.com/OCA/field-service/tree/18.0) lists repair order templates and worker skills. | Retrieve previous site issues, flag possible repeats and reuse category, skills and time estimates. | Let dispatchers inspect the source and edit suggestions. Never infer priority, ownership, contact permission or price. |
| [Zammad ticket summary](https://github.com/zammad/zammad/blob/develop/app/assets/javascripts/app/controllers/ticket_zoom/sidebar_ticket_summary.coffee) separates the request, conversation summary and next events. | Surface a concise internal handover with source excerpts and current deadlines. | Keep internal history in the authorized ticket view. No generated customer replies. |

The existing mobile app checks for missing information only on submission. Show the same checks as technicians type and give each failure a specific remedy. Preserve server validation and retry behavior.

Evaluate with pilot leads using time to log a repeat job, proportion of accepted suggestions subsequently corrected, duplicate warnings dismissed, and first-attempt completion rate. No telemetry or external AI provider is enabled.

## Using the features

1. In Work queue, choose a queue and type several words in any order. The search checks reference, address, issue, category and skill. Priority and owner criteria apply together. Counts describe the first 100 tickets loaded by the existing queue endpoint. Reset filters leaves the server queue selected.
2. In Customer intake, select a customer and site. The server checks desk access, applies the company filter and returns the latest 100 non-canceled tickets at that site. The history panel works before typing. Enter the issue to see up to three similar tickets. Open a possible duplicate to investigate. Use details copies the displayed category, skills and minutes into the editable draft. Check all three before logging. A missing match cannot rule out duplicates.
3. Open Ticket details to see the internal handover. It shows the newest eligible update and up to two additional relevant excerpts from the most recent 30 loaded events. Select an activity number to read the complete source. The handover is never sent to customers.
4. In My visits, choose Record work. Enter a summary and the actual parts used. Append parts to summary adds a line for review. Edit the summary if the parts change. Stock consumption remains separate. Review the checklist for the intended outcome and verify dates in company local time. The server still checks authorization, version, timing and transition rules.

## Local AI and limitations

The browser fits a sparse TF-IDF model to the authorized records in memory. Unicode word tokens and cosine similarity rank examples. Intake uses nearest-neighbor retrieval with a minimum score of 0.4 and at least two shared terms, or an almost identical vector above 0.99. These are retrieval heuristics, not probabilities. Exact wording, rare terms and short descriptions can skew results. The assistant does not interpret negation, translate synonyms or diagnose faults. The handover uses extractive ranking and truncates long excerpts at 220 characters. No external model account, persistent vector index or cross-company learning is involved.
