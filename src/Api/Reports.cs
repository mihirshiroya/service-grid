using Microsoft.EntityFrameworkCore;
using Reporting;
using System.Text;
public static partial class Desk
{
    private record History(Guid Id, string Reference, DateTimeOffset Opened, DateTimeOffset Response, DateTimeOffset Resolution, DateTimeOffset? Answered, DateTimeOffset? Fixed, DateTimeOffset? Reopened, DateTimeOffset? Canceled);
    private record Finished(Guid Id, Guid Ticket, Guid Technician, string Status, DateTimeOffset Recorded, decimal? Minutes, long Ordinal);
    private static async Task<IResult> ReadReport(string metric, DateOnly? from, DateOnly? through, DateTimeOffset? cutoff, Guid? technician, bool? csv, DeskDb db, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var at = cutoff?.ToUniversalTime() ?? now;
        if (at > now || at.Year < 2) return Results.BadRequest();
        var zone = await db.Database.SqlQueryRaw<string>("SELECT report_zone() AS \"Value\"").SingleAsync(ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, tz).DateTime);
        var last = through ?? today;
        var first = from ?? new DateOnly(last.Year, last.Month, 1);
        if (first > last || last > today || first.Year < 2) return Results.BadRequest();
        DateTimeOffset Start(DateOnly d) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue), tz);
        var begin = Start(first); var end = Start(last.AddDays(1));
        bool InRange(DateTimeOffset date) => date >= begin && date < end && date <= at;
        var rows = new List<Detail>();
        if (metric is "cash" or "net-billed")
        {
            rows.AddRange(await db.Database.SqlQuery<Detail>($"""
 SELECT id AS "Id",label AS "Label",amount AS "Value",NULL::uuid AS "Technician",NULL::numeric AS "Minutes"
 FROM report_money WHERE tenant_id={db.Tenant} AND metric={metric} AND recorded>={begin} AND recorded<{end} AND recorded<={at}
 """).ToArrayAsync(ct));
        }
        else if (metric is "completion" or "sla" or "first-visit" or "visits")
        {
            var history = await db.Database.SqlQuery<History>($"""
 SELECT t.id AS "Id",t.reference AS "Reference",t.opened AS "Opened",t.response_due AS "Response",t.resolution_due AS "Resolution",
 t.responded AS "Answered",max(e.recorded) FILTER(WHERE kind='Resolve') AS "Fixed",
 max(e.recorded) FILTER(WHERE kind='Reopen') AS "Reopened",max(e.recorded) FILTER(WHERE kind='Cancel') AS "Canceled"
 FROM tickets t LEFT JOIN ticket_entries e ON (e.tenant_id,e.ticket_id)=(t.tenant_id,t.id) AND e.recorded<={at}
 WHERE t.tenant_id={db.Tenant} AND t.opened<={at} AND t.opened<{end} GROUP BY t.tenant_id,t.id
 """).ToDictionaryAsync(t => t.Id, ct);
            static bool Done(History h) => h.Fixed != null && (h.Reopened == null || h.Fixed > h.Reopened);
            foreach (var h in history.Values)
            {
                if (metric == "completion" && InRange(h.Opened))
                {
                    var state = h.Canceled != null ? "Canceled" : Done(h) ? "Completed" : "Open";
                    rows.Add(new(h.Id, state, state == "Completed" ? 1 : 0));
                }
                if (metric == "sla")
                {
                    void Check(string name, DateTimeOffset due, DateTimeOffset? actual)
                    {
                        if (!InRange(due) || h.Canceled < due) return;
                        var met = actual <= due; rows.Add(new(h.Id, name + (met ? " met" : " missed"), met ? 1 : 0));
                    }
                    Check("Response", h.Response, h.Answered); Check("Resolution", h.Resolution, Done(h) ? h.Fixed : null);
                }
            }
            if (metric is "visits" or "first-visit")
            {
                var visits = await db.Database.SqlQuery<Finished>($"""
 SELECT id AS "Id",ticket_id AS "Ticket",technician_id AS "Technician",status AS "Status",recorded AS "Recorded", minutes AS "Minutes",ordinal AS "Ordinal"
 FROM report_visits WHERE tenant_id={db.Tenant} AND recorded>={begin} AND submitted<={at}
 """).ToArrayAsync(ct);
                var byJob = visits.ToLookup(v => v.Ticket);
                foreach (var v in visits.Where(v => v.Recorded < end && (technician == null || v.Technician == technician)))
                {
                    if (metric == "visits" && v.Status == "Completed") rows.Add(new(v.Id, v.Status, 1, v.Technician, v.Minutes));
                    if (metric == "first-visit" && v.Ordinal == 1 && history.TryGetValue(v.Ticket, out var h))
                    {
                        var success = v.Status == "Completed" && Done(h) && h.Reopened == null && !byJob[v.Ticket].Any(x => x.Ordinal > 1 && x.Recorded <= h.Fixed);
                        rows.Add(new(v.Ticket, h.Reopened != null ? "Reopened" : v.Status, success ? 1 : 0, v.Technician));
                    }
                }
            }
        }
        else return Results.NotFound();
        var report = new Report(metric, first, last, at, zone, rows.OrderBy(r => r.Id).ThenBy(r => r.Label).ToArray());
        return csv == true ? Results.File(Encoding.UTF8.GetBytes(report.Csv()), "text/csv", metric + ".csv") : Results.Ok(report);
    }
}
