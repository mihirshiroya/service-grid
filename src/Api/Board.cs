using Microsoft.EntityFrameworkCore;
using Scheduling;
using Workforce;

public record Assignment(Guid TicketId, string Reference, string Issue, string Skills, int Duration, long TicketVersion, Visit? Visit);
public record DispatchStaff(Guid Id, string Name);
public record DispatchBoard(string Timezone, DateOnly Start, int Days, DispatchStaff[] Staff, Assignment[] Jobs);
public static partial class Desk
{
    private static async Task<IResult> Board(DateOnly? from, int? days, DeskDb db, CancellationToken ct)
    {
        var directory = await Directory(db, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(directory.Timezone);
        var date = from ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
        var span = days ?? 1;
        if (span is not (1 or 7) || date.Year is < 2 or > 9998) return Results.BadRequest();
        var start = Capacity.Instant(date, default, zone);
        var end = Capacity.Instant(date.AddDays(span), default, zone);
        // Include unresolved alerts outside the visible calendar so they cannot be missed.
        var visits = db.Set<Visit>().Where(v => v.Status == "Booked" &&
            (v.ReassignReason != null || v.StartsAt < end && v.EndsAt > start));
        var jobs = await (from t in db.Tickets
                          join visit in visits on t.Id equals visit.TicketId into groupVisits
                          from v in groupVisits.DefaultIfEmpty()
                          where t.State == "Triaged" || t.State == "Waiting" || v != null
                          orderby t.Opened, t.Id
                          select new Assignment(t.Id, t.Reference, t.Issue, t.Skills, t.Duration, t.Version, v)).ToArrayAsync(ct);
        var staff = directory.Staff.Select(t => new DispatchStaff(t.Employee, t.Schedule?.Name ?? t.Employee.ToString())).ToArray();
        return Results.Ok(new DispatchBoard(directory.Timezone, date, span, staff, jobs));
    }
}
