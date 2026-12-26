using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Service;
using Workforce;

public record Attendance(Guid TenantId, Guid Id, Guid Employee, DateTimeOffset ShiftStart, DateTimeOffset ShiftEnd,
    DateTimeOffset PunchedIn, DateTimeOffset? PunchedOut, long Version)
{
    public bool MissingOut => PunchedOut is null && ShiftEnd <= DateTimeOffset.UtcNow;
}
public record PersonalAttendance;
public record Punch(string Action);
public record AttendanceView(string Timezone, Attendance[] Records);

public static partial class Desk
{
    private static void MapAttendance(RouteGroupBuilder api)
    {
        api.MapGet("/attendance/review", Review).WithName("AttendanceReview");
        api.MapPost("/attendance/corrections", Correct).WithName("CorrectAttendance").Produces<Receipt>();
        api.MapGet("/attendance/me", Sessions).WithMetadata(new PersonalAttendance()).WithName("MyAttendance");
        api.MapPost("/attendance/punches", Clock).WithMetadata(new PersonalAttendance()).WithName("Punch").Produces<Receipt>();
        api.MapGet("/attendance", Sessions).WithName("StaffAttendance");
    }

    private static async Task<BusinessClock> AttendanceCalendar(DeskDb db, CancellationToken ct)
    {
        var json = await db.Database.SqlQueryRaw<string>("SELECT attendance_calendar() AS \"Value\"").SingleAsync(ct);
        return JsonSerializer.Deserialize<BusinessClock>(json)!;
    }

    private static async Task<AttendanceView> Sessions(DeskDb db, HttpContext ctx, CancellationToken ct)
    {
        var personal = ctx.GetEndpoint()!.Metadata.GetMetadata<PersonalAttendance>() != null;
        var rows = await db.Set<Attendance>().Where(a => !personal || a.Employee == db.Actor)
            .OrderByDescending(a => a.PunchedOut == null).ThenByDescending(a => a.ShiftStart).Take(200).ToArrayAsync(ct);
        return new((await AttendanceCalendar(db, ct)).Timezone, rows);
    }

    private static async Task<IResult> Clock(Punch punch, DeskDb db, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var sessions = db.Set<Attendance>().Where(a => a.Employee == db.Actor);
        var open = await sessions.SingleOrDefaultAsync(a => a.PunchedOut == null, ct);
        if (punch.Action == "Out")
        {
            if (open is null) return Results.Conflict();
            db.Entry(open).CurrentValues.SetValues(open with { PunchedOut = now, Version = open.Version + 1 });
            return Results.Ok(new Receipt(open.Id));
        }
        if (punch.Action != "In") return Results.BadRequest();
        if (open is not null) return Results.Conflict();
        var profile = await db.Set<StaffPlan>().SingleOrDefaultAsync(s => s.Id == db.Actor, ct);
        if (profile is null) return Results.Conflict();
        var calendar = await AttendanceCalendar(db, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(calendar.Timezone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var roster = JsonSerializer.Deserialize<Roster>(profile.Schedule)!;
        var shift = Capacity.ExpandRange(roster, today, today, zone).FirstOrDefault(s => s.Span.Contains(now));
        if (shift is null || calendar.Holidays.Contains(today) || shift.Breaks.Any(b => b.Contains(now)) ||
           await db.Set<Leave>().AnyAsync(l => l.Employee == db.Actor && l.Starts <= now && l.Ends > now, ct) ||
           await sessions.AnyAsync(s => s.ShiftStart == shift.Span.Start, ct)) return Results.Conflict();
        var row = new Attendance(db.Tenant!.Value, Guid.NewGuid(), db.Actor, shift.Span.Start, shift.Span.End, now, null, 1);
        db.Add(row);
        return Results.Ok(new Receipt(row.Id));
    }
}
