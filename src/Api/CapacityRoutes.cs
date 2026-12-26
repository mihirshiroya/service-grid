using Microsoft.EntityFrameworkCore;
using Workforce;
using System.Text.Json;
using Service;

public record PreviousSchedule(Guid TenantId, Guid Id, Guid Employee, string Schedule,
    DateTimeOffset EffectiveFrom, DateTimeOffset EffectiveUntil);
public record StaffPlan(Guid TenantId, Guid Id, string Schedule, long Version, DateTimeOffset EffectiveFrom);
public record Leave(Guid TenantId, Guid Id, Guid Employee, DateTimeOffset Starts, DateTimeOffset Ends, Guid Approver);
public record PlanInput(Roster Schedule, long Version);
public record Technician(Guid Employee, Roster? Schedule, long Version, Window[] Leave);
public record DirectoryView(string Timezone, Technician[] Staff);

public sealed partial class DeskDb
{
    private void MapCapacity(ModelBuilder model)
    {
        Map<PreviousSchedule>(model, "previous_schedules");
        Map<StaffPlan>(model, "workforce_profiles");
        Map<Leave>(model, "approved_leave");
    }
    public Task<Guid[]> Technicians(CancellationToken ct) =>
        Database.SqlQueryRaw<Guid>("SELECT active_technicians() AS \"Value\"").ToArrayAsync(ct);

    public async Task<BusinessClock> Calendar(CancellationToken ct)
    {
        var json = await Database.SqlQueryRaw<string>("SELECT desk_calendar() AS \"Value\"").SingleAsync(ct);
        return JsonSerializer.Deserialize<BusinessClock>(json)!;
    }
}

public static partial class Desk
{
    private static void MapCapacityRoutes(RouteGroupBuilder api)
    {
        api.MapGet("/technicians", Directory).WithName("TechnicianDirectory");
        api.MapPut("/technicians/{id:guid}", SavePlan).WithName("SaveTechnician").Produces<Receipt>();
        api.MapPost("/technicians/{id:guid}/leave", ApproveLeave).WithName("ApproveLeave").Produces<Receipt>();
        api.MapGet("/availability", Available).WithName("Availability").Produces<Availability[]>();
    }

    private static async Task<DirectoryView> Directory(DeskDb db, CancellationToken ct)
    {
        var ids = await db.Technicians(ct);
        var plans = await db.Set<StaffPlan>().ToDictionaryAsync(p => p.Id, ct);
        var leave = await db.Set<Leave>().OrderBy(l => l.Starts).ToArrayAsync(ct);
        return new((await db.Calendar(ct)).Timezone, ids.Select(id =>
        {
            var plan = plans.GetValueOrDefault(id);
            return new Technician(id, plan is null ? null : JsonSerializer.Deserialize<Roster>(plan.Schedule),
                plan?.Version ?? 0, leave.Where(l => l.Employee == id).Select(l => new Window(l.Starts, l.Ends)).ToArray());
        }).ToArray());
    }

    private static async Task<IResult> SavePlan(Guid id, PlanInput input, DeskDb db, CancellationToken ct)
    {
        if (input.Schedule is null || !input.Schedule.Valid()) return Results.BadRequest();
        if (!(await db.Technicians(ct)).Contains(id)) return Results.NotFound();
        var old = await db.Set<StaffPlan>().SingleOrDefaultAsync(p => p.Id == id, ct);
        if ((old?.Version ?? 0) != input.Version) return Results.StatusCode(412);
        var row = new StaffPlan(db.Tenant!.Value, id, JsonSerializer.Serialize(input.Schedule), input.Version + 1, DateTimeOffset.UtcNow);
        if (old is null) db.Add(row);
        else
        {
            db.Add(new PreviousSchedule(old.TenantId, Guid.NewGuid(), id, old.Schedule, old.EffectiveFrom, row.EffectiveFrom));
            db.Entry(old).CurrentValues.SetValues(row);
        }
        return Results.Ok(new Receipt(id));
    }

    private static async Task<IResult> ApproveLeave(Guid id, Window input, DeskDb db, CancellationToken ct)
    {
        if (input.Start >= input.End) return Results.BadRequest();
        await LockTechnician(db, id, ct);
        if (!(await db.Technicians(ct)).Contains(id) || !await db.Set<StaffPlan>().AnyAsync(p => p.Id == id, ct))
            return Results.NotFound();
        var start = input.Start.ToUniversalTime();
        var end = input.End.ToUniversalTime();
        if (await db.Set<Leave>().AnyAsync(l => l.Employee == id && l.Starts < end && l.Ends > start, ct)) return Results.Conflict();
        var row = new Leave(db.Tenant!.Value, Guid.NewGuid(), id, start, end, db.Actor);
        db.Add(row);
        return Results.Ok(new Receipt(row.Id));
    }

    private static async Task<IResult> Available(string skill, string area, int duration, DateOnly from, DateOnly through,
        DeskDb db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(skill) || string.IsNullOrWhiteSpace(area) || duration is < 1 or > 1440 ||
            from.Year < 2 || through.Year > 9998 || through < from || through.DayNumber - from.DayNumber > 30) return Results.BadRequest();
        var directory = await Directory(db, ct);
        var calendar = await db.Calendar(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(calendar.Timezone);
        var results = directory.Staff.Select(t => t.Schedule is null ?
            new Availability(t.Employee, "Unconfigured", [], "Missing technician profile") :
            Capacity.Find(t.Employee, t.Schedule, skill, area, duration, from, through, zone, calendar.Holidays, t.Leave));
        return Results.Ok(results.OrderBy(r => r.Windows.FirstOrDefault()?.Start ?? DateTimeOffset.MaxValue)
            .ThenBy(r => r.Employee).ToArray());
    }
}
