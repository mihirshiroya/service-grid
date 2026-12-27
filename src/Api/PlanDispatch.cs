using Automation;
using Microsoft.EntityFrameworkCore;
using Scheduling;
using Workforce;
using Npgsql;

public record PendingJob(Guid Id, string Reference, string State, DateOnly Due);
public record Suggestion(string Technician, Booking? Slot, bool Enabled);
public record DispatchChoice(string Area, long Version);
public static partial class Desk
{
    private static IQueryable<PendingJob> PendingJobs(DeskDb db) =>
    from o in db.Set<Occurrence>()
    join t in db.Tickets on o.Id equals t.Id
    where t.State == "New" || t.State == "Triaged"
    orderby o.Due, t.Id
    select new PendingJob(t.Id, t.Reference, t.State, o.Due);
    private static void MapPlanDispatch(RouteGroupBuilder api)
    {
        api.MapGet("/maintenance/pending", (DeskDb db, CancellationToken ct) => PendingJobs(db).ToArrayAsync(ct)).WithName("PendingMaintenance");
        api.MapGet("/maintenance/{id:guid}/preview", async (Guid id, string area, DeskDb db, IConfiguration config, CancellationToken ct) =>
        await Suggest(id, area, db, config, ct) is { } result ? Results.Ok(result) : Results.NotFound()).WithName("PreviewMaintenance").Produces<Suggestion>();
        api.MapPost("/maintenance/{id:guid}/assign", AssignMaintenance).WithName("AssignMaintenance").Produces<Receipt>();
    }
    private static async Task<Suggestion?> Suggest(Guid id, string area, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(area) || area.Length > 100) return null;
        var job = await db.Set<Occurrence>().SingleOrDefaultAsync(o => o.Id == id, ct);
        if (job == null) return null;
        var ticket = await db.Tickets.AsNoTracking().SingleAsync(t => t.Id == id, ct);
        if (ticket.State != "Triaged") return null;
        var today = Today((await db.Calendar(ct)).Timezone);
        var date = job.Due < today ? today : job.Due;
        var result = await Available(ticket.Skills, area.Trim(), ticket.Duration, date, date, null, true, config, db, ct);
        var enabled = config.GetValue<bool>($"Automation:{db.Tenant}:DispatcherApproved");
        if (result is IValueHttpResult { Value: Availability[] rows } && rows.FirstOrDefault() is { Windows.Length: > 0 } best)
        {
            var start = best.Windows[0].Start;
            return new(best.Name, new(best.Employee, start, start.AddMinutes(ticket.Duration), ticket.Version, area.Trim()), enabled);
        }
        return new("No eligible opening", null, enabled);
    }
    private static async Task<IResult> AssignMaintenance(Guid id, DispatchChoice input, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        if (!config.GetValue<bool>($"Automation:{db.Tenant}:DispatcherApproved")) return Results.Forbid();
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var suggestion = await Suggest(id, input.Area, db, config, ct);
            if (suggestion == null) return Results.NotFound();
            if (suggestion.Slot is not { } slot) break;
            if (input.Version != slot.TicketVersion) return Results.StatusCode(412);
            var result = await SaveVisit(id, slot, null, db, config, ct);
            if (result is not IValueHttpResult { Value: Confirmation booked }) return result;
            try
            {
                await db.SaveChangesAsync(ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT desk_event('BookVisit',{booked.Visit.Id})", ct);
                return Results.Ok(new Receipt(booked.Visit.Id));
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "23P01", ConstraintName: "visit_no_overlap" })
            {
                // EF rolls the failed save back to its transaction savepoint. Discard stale entities before reranking.
                db.ChangeTracker.Clear();
            }
        }
        return Results.Problem(statusCode: 409, title: "No eligible slot. Maintenance remains in the dispatch queue.");
    }
}
