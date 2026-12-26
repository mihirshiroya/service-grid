using Microsoft.EntityFrameworkCore;
using Workforce;
using System.Text.Json;

public record AttendanceEdit(Guid TenantId, Guid Id, Guid SessionId, Guid Actor, DateTimeOffset AtUtc,
    string Reason, DateTimeOffset? OldIn, DateTimeOffset? OldOut, DateTimeOffset NewIn, DateTimeOffset NewOut);
public record Correction(Guid Employee, DateTimeOffset ShiftStart, DateTimeOffset In, DateTimeOffset Out,
    long Version, string Reason);
public record MissedShift(Guid Employee, DateTimeOffset Start, DateTimeOffset End);
public record AttendanceReview(MissedShift[] Missing, AttendanceEdit[] Edits);

public static partial class Desk
{
    private static async Task<MissedShift[]> Missing(DeskDb db, DateTimeOffset now, CancellationToken ct)
    {
        var calendar = await AttendanceCalendar(db, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(calendar.Timezone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var first = today.AddDays(-7);
        var threshold = Capacity.Instant(first, default, zone);
        var sessions = await db.Set<Attendance>().Where(s => s.ShiftStart >= threshold)
            .Select(s => new { s.Employee, s.ShiftStart }).ToArrayAsync(ct);
        var existing = sessions.Select(s => (s.Employee, s.ShiftStart)).ToHashSet();
        var current = await db.Set<StaffPlan>().ToArrayAsync(ct);
        var previous = await db.Set<PreviousSchedule>().Where(s => s.EffectiveUntil > threshold).ToArrayAsync(ct);
        var profiles = previous.Concat(current.Select(s => new PreviousSchedule(s.TenantId, Guid.Empty,
            s.Id, s.Schedule, s.EffectiveFrom, DateTimeOffset.MaxValue)));
        var approved = await db.Set<Leave>().Where(l => l.Ends > threshold).ToArrayAsync(ct);
        var missing = new List<MissedShift>();
        foreach (var profile in profiles)
        {
            var roster = JsonSerializer.Deserialize<Roster>(profile.Schedule)!;
            foreach (var shift in Capacity.ExpandRange(roster, first, today, zone))
            {
                var span = shift.Span;
                if (span.Start < threshold || span.Start < profile.EffectiveFrom || span.Start >= profile.EffectiveUntil || span.End > now ||
                    existing.Contains((profile.Employee, span.Start))) continue;
                IEnumerable<Window> windows = [span];
                var blocks = shift.Breaks.Concat(approved.Where(l => l.Employee == profile.Employee)
                    .Select(l => new Window(l.Starts, l.Ends))).Concat(calendar.Holidays.Where(d => d >= first && d <= today)
                    .Select(d => new Window(Capacity.Instant(d, default, zone), Capacity.Instant(d.AddDays(1), default, zone))));
                foreach (var block in blocks) windows = windows.SelectMany(w => w.Except(block)).ToArray();
                if (windows.Any()) missing.Add(new(profile.Employee, span.Start, span.End));
            }
        }
        return missing.ToArray();
    }

    private static async Task<AttendanceReview> Review(DeskDb db, CancellationToken ct)
        => new(await Missing(db, DateTimeOffset.UtcNow, ct), await db.Set<AttendanceEdit>()
            .OrderByDescending(e => e.AtUtc).Take(200).ToArrayAsync(ct));

    private static async Task<IResult> Correct(Correction input, DeskDb db, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var start = input.ShiftStart.ToUniversalTime();
        var arrived = input.In.ToUniversalTime();
        var left = input.Out.ToUniversalTime();
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 500 || left <= arrived || left > now)
            return Results.BadRequest();
        var sessions = db.Set<Attendance>().Where(s => s.Employee == input.Employee);
        var row = await sessions.SingleOrDefaultAsync(s => s.ShiftStart == start, ct);
        if ((row?.Version ?? 0) != input.Version) return Results.StatusCode(412);
        if (await sessions.AnyAsync(s => s.ShiftStart != start && s.PunchedIn < left &&
            (s.PunchedOut == null || s.PunchedOut > arrived), ct)) return Results.Conflict();
        var beforeIn = row?.PunchedIn;
        var beforeOut = row?.PunchedOut;
        var id = row?.Id ?? Guid.NewGuid();
        var tenant = db.Tenant!.Value;
        if (row is null)
        {
            var missed = (await Missing(db, now, ct)).SingleOrDefault(s => s.Employee == input.Employee && s.Start == start);
            if (missed is null) return Results.NotFound();
            db.Add(new Attendance(tenant, id, input.Employee, start, missed.End, arrived, left, 1));
            await db.SaveChangesAsync(ct);
        }
        else db.Entry(row).CurrentValues.SetValues(row with { PunchedIn = arrived, PunchedOut = left, Version = row.Version + 1 });
        db.Add(new AttendanceEdit(tenant, Guid.NewGuid(), id, db.Actor, now, input.Reason.Trim(),
             beforeIn, beforeOut, arrived, left));
        return Results.Ok(new Receipt(id));
    }
}
