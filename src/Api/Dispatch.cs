using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scheduling;
using Workforce;

public record BookingOperation(string Name, bool Move);
public static partial class Desk
{
    private static async Task<IResult> CancelVisit(Guid id, Service.TicketChange input, DeskDb db, CancellationToken ct)
    {
        var v = await db.Set<Visit>().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (v == null) return Results.NotFound();
        if (v.Version != input.Version) return Results.StatusCode(412);
        if (v.Status != "Booked") return Results.Conflict();
        if (input.Action != "Cancel" || string.IsNullOrWhiteSpace(input.Text) || input.Text.Length > 1000) return Results.BadRequest();
        var ticket = await db.Tickets.SingleAsync(t => t.Id == v.TicketId, ct);
        if (ticket.State != "Scheduled") return Results.Conflict();
        db.Entry(v).CurrentValues.SetValues(v with { Status = "Canceled", Version = v.Version + 1, ReassignReason = null });
        var remaining = await db.Set<Visit>().AnyAsync(x => x.Id != id && x.TicketId == ticket.Id &&
            (x.Status == "Booked" || x.Status == "On site" || x.Status == "En route"), ct);
        var updated = ticket with { State = remaining ? ticket.State : "Triaged", Version = ticket.Version + 1 };
        db.Entry(ticket).CurrentValues.SetValues(updated);
        Record(db, updated, "Visit canceled", input.Text.Trim());
        return Results.Ok(new Receipt(id));
    }
    private static void MapDispatch(RouteGroupBuilder api)
    {
        api.MapPost("/visits/{id:guid}/cancel", CancelVisit).WithName("CancelVisit").Produces<Receipt>();
        MapDelivery(api);
        api.MapGet("/dispatch", Board).WithName("DispatchBoard").Produces<DispatchBoard>();
        api.MapGet("/visits/{id:guid}", async (Guid id, DeskDb db, CancellationToken ct) =>
            await db.Set<Visit>().SingleOrDefaultAsync(v => v.Id == id, ct) is Visit v ? Results.Ok(v) : Results.NotFound())
            .WithName("GetVisit").Produces<Visit>();
        api.MapPost("/tickets/{id:guid}/visits", Book).WithName("BookVisit")
            .WithMetadata(new BookingOperation("BookVisit", false)).Produces<Confirmation>(201).ProducesProblem(409).Produces(412);
        api.MapPatch("/visits/{id:guid}", Move).WithName("MoveVisit")
            .WithMetadata(new BookingOperation("MoveVisit", true)).Produces<Confirmation>().ProducesProblem(409).Produces(412);
        api.MapPost("/me/visits/{id:guid}/transitions", FieldChange).WithName("FieldChange").WithMetadata(new PersonalAttendance()).Produces<Receipt>();
        api.MapGet("/me/visits", async (DeskDb db, CancellationToken ct) =>
            await (from v in db.Set<Visit>()
                   join d in db.Database.SqlQueryRaw<FieldContact>("""
                       SELECT visit_id AS "VisitId", contact AS "Contact", phone AS "Phone", email AS "Email", issue AS "Issue" FROM field_contacts()
                       """) on v.Id equals d.VisitId
                   where v.TechnicianId == db.Actor && v.ReassignReason == null
                   orderby v.StartsAt, v.Id
                   select new FieldVisit(v.TenantId, v.BufferMinutes, v.Id, v.TicketId, v.TechnicianId, v.StartsAt, v.EndsAt, v.Status, v.Version, v.Address, v.Area, v.Parts, v.Instructions, d))
                   .ToArrayAsync(ct)).Produces<FieldVisit[]>().WithName("AssignedVisits").WithMetadata(new PersonalAttendance());
    }

    private static Task LockTechnician(DeskDb db, Guid employee, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM workforce_profiles WHERE tenant_id={db.Tenant!.Value} AND id={employee} FOR UPDATE", ct);

    private static IResult Confirm(Confirmation result, bool move) => move
        ? Results.Ok(result) : Results.Created($"/api/v1/visits/{result.Visit.Id}", result);

    private static async Task<object?> ProtectedBooking(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next, DeskDb db, BookingOperation operation, CancellationToken ct)
    {
        var request = invocation.HttpContext.Request;
        if (!Guid.TryParse(request.Headers["Idempotency-Key"], out var key) || key == Guid.Empty) return Results.BadRequest();
        var input = invocation.Arguments.OfType<Booking>().Single();
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Target = invocation.Arguments.OfType<Guid>().Single(), Input = input })));
        var previous = await db.Set<BookingRequest>().SingleOrDefaultAsync(r =>
            r.Id == key && r.Actor == db.Actor && r.Operation == operation.Name, ct);
        if (previous != null) return previous.Fingerprint == hash ?
            Confirm(JsonSerializer.Deserialize<Confirmation>(previous.Response)!, operation.Move) :
            Results.Problem(statusCode: 409, title: "Use a new key for a changed booking.");
        var result = await next(invocation);
        if (result is not IValueHttpResult { Value: Confirmation confirmation }) return result;
        db.Add(new BookingRequest(db.Tenant!.Value, db.Actor, operation.Name, key, hash, JsonSerializer.Serialize(confirmation)));
        try
        {
            await db.SaveChangesAsync(ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT desk_event({operation.Name},{confirmation.Visit.Id})", ct);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.StatusCode(412);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "23P01", ConstraintName: "visit_no_overlap" })
        {
            return Results.Problem(statusCode: 409, title: "Technician already booked during this window.");
        }
    }

    private static Task<IResult> Book(Guid id, Booking input, DeskDb db, IConfiguration config, CancellationToken ct)
        => SaveVisit(id, input, null, db, config, ct);

    private static async Task<IResult> Move(Guid id, Booking input, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        var previous = await db.Set<Visit>().SingleOrDefaultAsync(v => v.Id == id, ct);
        if (previous == null) return Results.NotFound();
        if (input.VisitVersion != previous.Version) return Results.StatusCode(412);
        if (previous.Status != "Booked") return Results.Conflict();
        return await SaveVisit(previous.TicketId, input, previous, db, config, ct);
    }

    private static int Buffer(IConfiguration config) => Math.Clamp(config.GetValue<int>("Scheduling:BufferMinutes"), 0, 240);

    private record AssignmentProfile(string? Schedule, string Calendar, string Absences);
    private static async Task<IResult> SaveVisit(Guid ticketId, Booking input, Visit? previous, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        var ticket = await db.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId, ct);
        if (ticket == null) return Results.NotFound();
        if (input.TicketVersion != ticket.Version) return Results.StatusCode(412);
        if (previous is null ? ticket.State is not ("Triaged" or "Waiting") : ticket.State != "Scheduled")
            return Results.Problem(statusCode: 409, title: "Ticket is not ready for this booking.");
        var start = input.StartsAt.ToUniversalTime();
        var end = input.EndsAt.ToUniversalTime();
        if (input.Parts?.Length > 1000 || input.Instructions?.Length > 2000 || start < DateTimeOffset.UtcNow || end.Year >= 9999 || start.Ticks % 10 != 0 ||
            end - start != TimeSpan.FromMinutes(ticket.Duration) || string.IsNullOrWhiteSpace(input.Area) || input.Area.Length > 100)
            return Results.BadRequest();

        var profile = await db.Database.SqlQuery<AssignmentProfile>($"""
            SELECT schedule AS "Schedule",calendar AS "Calendar",absences AS "Absences"
            FROM booking_profile({input.TechnicianId},{start},{end})
            """).SingleOrDefaultAsync(ct);
        if (profile == null) return Results.NotFound();
        if (profile.Schedule == null) return Results.Problem(statusCode: 409, title: "Technician profile missing.");
        var roster = JsonSerializer.Deserialize<Roster>(profile.Schedule)!;
        var leave = JsonSerializer.Deserialize<Window[]>(profile.Absences)!;
        var calendar = JsonSerializer.Deserialize<Service.BusinessClock>(profile.Calendar)!;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(calendar.Timezone);
        var from = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(start, zone).DateTime);
        var through = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(end, zone).DateTime);
        var skills = ticket.Skills.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (skills.Length == 0) return Results.Problem(statusCode: 409, title: "Triage must specify skills.");
        foreach (var skill in skills)
        {
            var capacity = Capacity.Find(input.TechnicianId, roster, skill, input.Area, ticket.Duration, from, through,
                zone, calendar.Holidays, leave);
            if (!capacity.Windows.Any(w => w.Start <= start && w.End >= end))
                return Results.Problem(statusCode: 409, title: capacity.Reason ?? "Outside eligible hours.");
        }
        var visit = new Visit(ticket.TenantId, previous?.Id ?? Guid.NewGuid(), ticket.Id, input.TechnicianId, start, end,
            Buffer(config), input.Area.Trim(), ticket.Address, "Booked", (previous?.Version ?? 0) + 1, null, input.Parts ?? previous?.Parts ?? "", input.Instructions ?? previous?.Instructions ?? "");
        if (previous is null) db.Add(visit);
        else db.Entry(previous).CurrentValues.SetValues(visit);
        var updated = ticket with { State = "Scheduled", ReviewAt = null, Version = ticket.Version + 1 };
        db.Entry(ticket).CurrentValues.SetValues(updated);
        Record(db, updated, previous is null ? "Booked" : "Rescheduled", $"{roster.Name} · {start:O} – {end:O}");
        return Confirm(new(visit, updated.Version), previous != null);
    }
}
