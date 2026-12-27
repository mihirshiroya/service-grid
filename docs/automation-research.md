# Field service automation research

The product comparisons below informed the implementation. They are desk research. Pilot interviews and measured savings remain outstanding.

| Observed pattern | ServiceGrid opportunity | Guardrail |
|---|---|---|
| [Frappe Helpdesk](https://github.com/frappe/helpdesk/tree/develop) combines SLA tracking, assignment rules and ticket timelines. | Search the active queue and expose priority and ownership without opening every ticket. | Keep the existing server queue and its deadline order. Label counts as loaded results. |
| [OCA Field Service](https://github.com/OCA/field-service/tree/18.0) lists repair order templates and worker skills. | Retrieve previous site issues, flag possible repeats and reuse category, skills and time estimates. | Let dispatchers inspect the source and edit suggestions. Never infer priority, ownership, contact permission or price. |
| [Zammad ticket summary](https://github.com/zammad/zammad/blob/develop/app/assets/javascripts/app/controllers/ticket_zoom/sidebar_ticket_summary.coffee) separates the request, conversation summary and next events. | Surface a concise internal handover with source excerpts and current deadlines. | Keep internal history in the authorized ticket view. No generated customer replies. |

The existing mobile app checks for missing information only on submission. Show the same checks as technicians type and give each failure a specific remedy. Preserve server validation and retry behavior.

Evaluate with pilot leads using time to log a repeat job, proportion of accepted suggestions subsequently corrected, duplicate warnings dismissed, and first-attempt completion rate. No telemetry or external AI provider is enabled.
