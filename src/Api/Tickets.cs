using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Service;
using Scheduling;

public sealed partial class DeskDb
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Entry> Entries => Set<Entry>();
    partial void MapTickets(ModelBuilder model)
    {
        Map<Ticket>(model, "tickets");
        Map<Entry>(model, "ticket_entries");
    }
}

public record SiteExample(Guid Id, string Reference, string Issue, string Category, string Skills, int Duration, string State, DateTimeOffset Opened);

public static partial class Desk
{
    static partial void MapTicketRoutes(RouteGroupBuilder api)
    {
        MapFollowUps(api);
        api.MapGet("/sites/{siteId:guid}/history", async (Guid siteId, DeskDb db, CancellationToken ct) =>
            await db.Tickets.AsNoTracking().Where(t => t.SiteId == siteId && t.State != "Canceled")
                .OrderByDescending(t => t.Opened).ThenBy(t => t.Id).Take(100)
                .Select(t => new SiteExample(t.Id, t.Reference, t.Issue, t.Category, t.Skills, t.Duration, t.State, t.Opened))
                .ToArrayAsync(ct)).WithName("SiteHistory").Produces<SiteExample[]>();
        api.MapPost("/tickets", Open).WithName("OpenTicket").Produces<Receipt>();
        api.MapGet("/tickets/{id:guid}", async (Guid id, DeskDb db, CancellationToken ct) =>
            await db.Tickets.SingleOrDefaultAsync(t => t.Id == id, ct) is Ticket t ? Results.Ok(t) : Results.NotFound())
            .WithName("GetTicket").Produces<Ticket>();
        api.MapGet("/tickets", List).WithName("ListTickets");
        api.MapPost("/tickets/{id:guid}/transitions", Change).WithName("TransitionTicket").Produces<TransitionReceipt>();
        api.MapPost("/tickets/{id:guid}/entries", AddEntry).WithName("AddTicketEntry").Produces<Receipt>();
        api.MapGet("/tickets/{id:guid}/entries", async (Guid id, long? before, DeskDb db, CancellationToken ct) =>
        {
            if (!await db.Tickets.AnyAsync(t => t.Id == id, ct)) return Results.NotFound();
            return Results.Ok(await db.Entries.Where(e => e.TicketId == id && e.Position < (before ?? long.MaxValue))
                .OrderByDescending(e => e.Position).Take(30).ToArrayAsync(ct));
        }).WithName("TicketTimeline").Produces<Entry[]>();
    }

    private static async Task<IResult> Open(Intake input, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        if (input.Priority is not ("High" or "Normal" or "Low")) return Results.BadRequest();
        var target = config.GetSection("DeskTargets:" + input.Priority).Get<Target>() ?? input.Priority switch
        {
            "High" => new Target(120, 480),
            "Normal" => new Target(240, 960),
            "Low" => new Target(480, 1440),
            _ => null
        };
        if (target is null || target.Response < 1 || target.Resolution < target.Response ||
            input.Duration is < 1 or > 1440 || input.Skills is not { Length: <= 500 } ||
            new[] { input.Channel, input.Category, input.Issue, input.Priority }.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 2000))
            return Results.BadRequest();
        var site = await db.Sites.SingleOrDefaultAsync(s => s.CustomerId == input.CustomerId && s.Id == input.SiteId, ct);
        if (site is null || !await db.Customers.AnyAsync(c => c.Id == input.CustomerId && !c.Archived, ct)) return Results.NotFound();
        var json = await db.Database.SqlQueryRaw<string>("SELECT desk_calendar() AS \"Value\"").SingleAsync(ct);
        var calendar = JsonSerializer.Deserialize<BusinessClock>(json)!;
        if (calendar.Hours.Count == 0) return Results.Problem(statusCode: 409, title: "Set company business hours before intake.");
        if (input.RepeatOf is Guid parent && !await db.Tickets.AnyAsync(t => t.Id == parent && t.CustomerId == site.CustomerId &&
            t.SiteId == site.Id && t.State == "Closed", ct)) return Results.NotFound();
        var now = DateTimeOffset.UtcNow;
        var number = await db.Tickets.LongCountAsync(ct) + 1;
        var ticket = new Ticket(db.Tenant!.Value, Guid.NewGuid(), site.CustomerId, site.Id, site.Address, $"SG-{number:D5}",
            input.Channel, input.Issue, input.Category, input.Priority, input.Skills, input.Duration, input.TakeOwnership ? db.Actor : null,
            "New", now, calendar.Due(now, target.Response), calendar.Due(now, target.Resolution),
            calendar.Due(now, (int)Math.Ceiling(target.Response * 0.8)), calendar.Due(now, (int)Math.Ceiling(target.Resolution * 0.8)),
            null, JsonSerializer.Serialize(new { calendar, target }), 1, RepeatOf: input.RepeatOf);
        db.Add(ticket);
        await db.SaveChangesAsync(ct);
        return Record(db, ticket, "Opened", ticket.Reference);
    }

    private static Task<Ticket[]> List(string? queue, DeskDb db, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var rows = queue == "history" ? db.Tickets : db.Tickets.Where(t => t.State != "Canceled" && t.State != "Closed");
        rows = queue switch
        {
            "unassigned" => rows.Where(t => t.Owner == null),
            "overdue" => rows.Where(t => t.State != "Resolved" && (t.Responded == null ? t.ResponseDue : t.ResolutionDue) <= now),
            "due" => rows.Where(t => t.State != "Resolved" && (t.Responded == null ? t.WarnAt : t.ResolutionWarn) <= now &&
                (t.Responded == null ? t.ResponseDue : t.ResolutionDue) > now),
            "waiting" => rows.Where(t => t.State == "Waiting"),
            _ => rows
        };
        return rows.AsNoTracking().OrderBy(t => t.Responded == null ? t.ResponseDue : t.ResolutionDue).ThenBy(t => t.Id).Take(100).ToArrayAsync(ct);
    }

    private static Task<IResult> Change(Guid id, TicketChange input, DeskDb db, CancellationToken ct)
        => Update(id, input, db, true, ct);
    private static Task<IResult> AddEntry(Guid id, TicketChange input, DeskDb db, CancellationToken ct)
        => Update(id, input, db, false, ct);

    private static async Task<IResult> Update(Guid id, TicketChange input, DeskDb db, bool transition, CancellationToken ct)
    {
        var old = await db.Tickets.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct);
        if (old is null) return Results.NotFound();
        if (old.Version != input.Version) return Results.StatusCode(412);
        if (string.IsNullOrWhiteSpace(input.Text) || input.Text.Length > 4000) return Results.BadRequest();
        if (transition && !old.Actions.Contains(input.Action)) return Results.Conflict();
        if (!transition && input.Action is not ("Private" or "Reply" or "Connected" or "Missed")) return Results.BadRequest();
        if (input.Action == "Triage" && input.Text.Length > 500) return Results.BadRequest();
        if (input.Action is "Resolve" or "Cancel")
        {
            var active = await db.Set<Visit>().Where(v => v.TicketId == id && (v.Status == "Booked" || v.Status == "En route" || v.Status == "On site")).ToArrayAsync(ct);
            if (input.Action == "Resolve" && active.Length != 0) return Results.Conflict();
            if (input.Action == "Cancel")
            {
                foreach (var v in active) db.Entry(v).CurrentValues.SetValues(v with { Status = "Canceled", Version = v.Version + 1, ReassignReason = null });
                await db.SaveChangesAsync(ct);
                foreach (var v in active) await db.Database.ExecuteSqlInterpolatedAsync($"SELECT desk_event('CancelVisit',{v.Id})", ct);
            }
        }
        var updated = input.Action switch
        {
            "Triage" => old with { State = "Triaged", Skills = input.Text },
            "Resolve" => old with { State = "Resolved", Resumed = false, Proposed = false },
            "Close" => old with { State = "Closed" },
            "Reopen" => old with { State = "Triaged" },
            "Resume" => old with { State = "In progress", Resumed = true, ReviewAt = null },
            "Cancel" => old with { State = "Canceled", Proposed = false, ReviewAt = null },
            "Reply" or "Connected" => old with { Responded = old.Responded ?? DateTimeOffset.UtcNow },
            _ => old
        };
        updated = updated with { Version = old.Version + 1 };
        db.Attach(old);
        db.Entry(old).CurrentValues.SetValues(updated);
        return Record(db, updated, input.Action, input.Text);
    }

    private static IResult Record(DeskDb db, Ticket ticket, string kind, string text)
    {
        db.Add(new Entry(ticket.TenantId, Guid.NewGuid(), ticket.Id, db.Actor, kind, text, DateTimeOffset.UtcNow, ticket.Version));
        return Results.Ok(new Receipt(ticket.Id));
    }
}
