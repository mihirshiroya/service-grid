using Microsoft.EntityFrameworkCore;

public record PilotMetrics(DateOnly From, DateOnly Through, string Timezone, int Booked, double? MedianMinutes, int Completed, int SameDay, int Backlog)
{
    public double? Percent => Completed == 0 ? null : Math.Round(100d * SameDay / Completed, 1);
}
public static partial class Desk
{
    private static async Task<IResult> Pilot(DateOnly? through, DeskDb db, CancellationToken ct)
    {
        var zone = (await db.Calendar(ct)).Timezone;
        var end = through ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        if (end.Year is < 2 or > 9998) return Results.BadRequest();
        var from = end.AddDays(-6);
        var metrics = await db.Database.SqlQuery<PilotMetrics>($"""
            WITH intake AS (
                SELECT t.opened,t.state,(SELECT min(e.recorded) FROM ticket_entries e
                    WHERE (e.tenant_id,e.ticket_id)=(t.tenant_id,t.id) AND e.kind='Booked') AS booked
                FROM tickets t
            ), sample AS (
                SELECT extract(epoch from (booked-opened))/60.0 AS minutes FROM intake
                WHERE (opened AT TIME ZONE {zone})::date BETWEEN {from} AND {end} AND booked IS NOT NULL
            ), work AS (
                SELECT (recorded AT TIME ZONE {zone})::date=(coalesce(finished_at,recorded) AT TIME ZONE {zone})::date AS timely
                FROM field_steps WHERE status='Completed' AND
                    (coalesce(finished_at,recorded) AT TIME ZONE {zone})::date BETWEEN {from} AND {end}
            )
            SELECT {from} AS "From",{end} AS "Through",{zone} AS "Timezone",
                (SELECT count(*)::int FROM sample) AS "Booked",
                (SELECT percentile_cont(0.5) WITHIN GROUP(ORDER BY minutes::float8) FROM sample) AS "MedianMinutes",
                (SELECT count(*)::int FROM work) AS "Completed",
                (SELECT count(*)::int FROM work WHERE timely) AS "SameDay",
                (SELECT count(*)::int FROM intake WHERE state IN ('New','Triaged','Waiting')) AS "Backlog"
            """).SingleAsync(ct);
        return Results.Ok(metrics);
    }
}
