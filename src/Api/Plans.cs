using Automation;
using Microsoft.EntityFrameworkCore;
public static partial class Desk
{
    private static void MapAutomation(RouteGroupBuilder api)
    {
        api.MapGet("/automation", async (DeskDb db, CancellationToken ct) => new AutomationBoard(
        await db.Set<Plan>().OrderBy(p => p.Starts).ToArrayAsync(ct),
        await db.Set<SlaAlert>().Where(a => db.Tickets.Any(t => t.Id == a.TicketId && t.State != "Closed" && t.State != "Resolved" && t.State != "Canceled" && (a.Target == "Resolution" || t.Responded == null)) &&
        (a.Stage == "Breach" || !db.Set<SlaAlert>().Any(b => b.TicketId == a.TicketId && b.Target == a.Target && b.Stage == "Breach"))).OrderByDescending(a => a.Recorded).ToArrayAsync(ct))).WithName("AutomationBoard");
        api.MapPost("/plans", AddPlan).WithName("AddPlan").Produces<Receipt>();
        api.MapPost("/plans/{id:guid}/{action}", ChangePlan).WithName("ChangePlan").Produces<Receipt>();
    }
    private static async Task<IResult> AddPlan(SchedulePlan input, DeskDb db, CancellationToken ct)
    {
        if (input.Starts > input.Ends || input.Ends.Year > 9900 || input.Months is < 1 or > 120 || input.LeadDays is < 0 or > 3650 || string.IsNullOrWhiteSpace(input.Description) || input.Description.Length > 1800) return Results.BadRequest();
        if (!await db.Sites.AnyAsync(s => s.CustomerId == input.CustomerId && s.Id == input.SiteId, ct)) return Results.NotFound();
        var plan = new Plan(db.Tenant!.Value, Guid.NewGuid(), input.CustomerId, input.SiteId, input.Starts, input.Ends, input.Months, input.LeadDays, input.Description, 0, false);
        db.Add(plan); return Results.Ok(new Receipt(plan.Id));
    }
    private static async Task<IResult> ChangePlan(Guid id, string action, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        var plan = await db.Set<Plan>().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (plan == null) return Results.NotFound();
        var updated = plan;
        if (action == "run")
        {
            if (plan.Paused) return Results.Conflict();
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById((await db.Calendar(ct)).Timezone)).DateTime);
            for (int i = 0; i < 30 && updated.Preview is [var due, ..] && due <= today.AddDays(plan.LeadDays); i++)
            {
                var result = await Open(new(plan.CustomerId, plan.SiteId, "Plan", $"{plan.Description} · {due:yyyy-MM-dd}", "Maintenance", "Normal", "", 60, false), db, config, ct);
                if (result is not IValueHttpResult { Value: Receipt ticket }) return result;
                db.Add(new Occurrence(plan.TenantId, ticket.Id, plan.Id, due));
                await db.SaveChangesAsync(ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT desk_event('OpenTicket',{ticket.Id})", ct);
                updated = updated with { Generated = updated.Generated + 1 };
            }
        }
        else if (action is "pause" or "resume") updated = plan with { Paused = action == "pause" };
        else return Results.BadRequest();
        db.Entry(plan).CurrentValues.SetValues(updated);
        return Results.Ok(new Receipt(id));
    }
}
