using Scheduling;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using CRM;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

public record DeskRequest(Guid TenantId, Guid Id, Guid Actor, string Fingerprint, Guid ResultId, string? Transition = null);

public sealed partial class DeskDb(DbContextOptions<DeskDb> options) : DbContext(options)
{
    public Guid? Tenant { get; set; }
    public Guid Actor { get; set; }
    public List<string> PendingFiles { get; } = [];
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Site> Sites => Set<Site>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        Map<Automation.Plan>(model, "plans"); Map<Automation.Occurrence>(model, "occurrences"); Map<Automation.SlaAlert>(model, "sla_alerts");
        Map<Finance.Bill>(model, "bills"); Map<Finance.Settlement>(model, "settlements");
        Map<Inventory.Stock>(model, "stock"); Map<Inventory.Movement>(model, "stock_moves");
        Map<Customer>(model, "customers");
        Map<ImportSource>(model, "import_sources");
        Map<Site>(model, "sites");
        Map<DeskRequest>(model, "desk_requests");
        MapTickets(model);
        Map<Visit>(model, "visits");
        Map<Evidence>(model, "evidence");
        Map<UploadGrant>(model, "upload_grants");
        model.Entity<Visit>().Property(v => v.Version).IsConcurrencyToken();
        Map<BookingRequest>(model, "booking_requests");
        model.Entity<BookingRequest>().HasKey(r => new { r.TenantId, r.Actor, r.Operation, r.Id });
        MapCapacity(model);
        Map<Attendance>(model, "attendance");
        Map<AttendanceEdit>(model, "attendance_edits");
    }

    partial void MapTickets(ModelBuilder model);

    private void Map<T>(ModelBuilder model, string table) where T : class
    {
        var entity = model.Entity<T>().ToTable(table);
        entity.HasKey("TenantId", "Id");
        entity.HasQueryFilter(row => EF.Property<Guid>(row, "TenantId") == Tenant);
        foreach (var property in entity.Metadata.GetProperties())
            property.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
    }
}

public static partial class Desk
{
    public static void MapDesk(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization().AddEndpointFilter(Authorize);
        api.MapPost("/customers", CreateCustomer).WithName("CreateCustomer").Produces<Receipt>();
        api.MapGet("/customers", Search).WithName("FindCustomers");
        MapTicketRoutes(api);
        MapCapacityRoutes(api);
        MapAttendance(api);
        MapDispatch(api);
        MapStock(api);
        MapFinance(api);
        MapAutomation(api);
        MapPlanDispatch(api);
        api.MapGet("/reports/{metric}", ReadReport).WithName("ReadReport").Produces<Reporting.Report>();
        MapEvidence(api);
        api.MapGet("/pilot/metrics", Pilot).WithName("PilotMetrics").Produces<PilotMetrics>();
        api.MapPost("/imports/customers/preview", (ImportRequest input, DeskDb db, CancellationToken ct) => ImportCustomers(input, db, ct, false)).WithName("PreviewCustomers").Produces<ImportReport>();
        api.MapPost("/imports/customers", (ImportRequest input, DeskDb db, CancellationToken ct) => ImportCustomers(input, db, ct, true)).WithName("ImportCustomers").Produces<Receipt>().Produces<ImportReport>(409);
        api.MapGet("/notifications", (long? after, DeskDb db, CancellationToken ct) => ReadInbox(db, after ?? 0, ct)).WithName("Notifications").WithMetadata(new PersonalAttendance()).Produces<Notice[]>();
        api.MapPatch("/sites/{id:guid}", EditSite).WithName("EditSite").Produces<Receipt>();
        api.MapPost("/customers/{id:guid}/archive", Archive).WithName("ArchiveCustomer").Produces<Receipt>();
    }

    static partial void MapTicketRoutes(RouteGroupBuilder api);

    private static async ValueTask<object?> Authorize(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var ctx = invocation.HttpContext;
        var ct = ctx.RequestAborted;
        ctx.Response.Headers.CacheControl = "no-store";
        var personal = ctx.GetEndpoint()!.Metadata.GetMetadata<PersonalAttendance>() != null;
        var finance = ctx.GetEndpoint()!.Metadata.GetMetadata<FinanceAccess>() != null || ctx.Request.RouteValues["metric"] is "cash" or "net-billed";
        if (!Guid.TryParse(ctx.User.FindFirstValue("company"), out var tenant) ||
            (!personal && !ctx.User.HasClaim("amr", "mfa"))) return Results.Forbid();
        if (ctx.Request.Headers.TryGetValue("X-Company-ID", out var expected) && expected.ToString() != tenant.ToString())
            return Results.Conflict();
        var write = !HttpMethods.IsGet(ctx.Request.Method);
        if (write && !await ctx.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(ctx))
            return Results.BadRequest();

        var db = ctx.RequestServices.GetRequiredService<DeskDb>();
        db.Tenant = tenant;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT set_config('app.issuer',{ctx.User.FindFirstValue("iss")!},true),
                   set_config('app.subject',{ctx.User.FindFirstValue("sub")!},true),
                   set_config('app.tenant_id',{tenant.ToString()},true),
                   set_config('app.lookup','off',true)
            """, ct);
        if (write)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({tenant.ToString()},0))", ct);
        db.Actor = finance ? await db.Database.SqlQueryRaw<Guid>("""SELECT id AS "Value" FROM memberships WHERE active AND role IN ('Administrator','Accountant')""").SingleOrDefaultAsync(ct) : personal
            ? await db.Database.SqlQueryRaw<Guid>("""SELECT id AS "Value" FROM memberships WHERE active AND role='Technician'""").SingleOrDefaultAsync(ct)
            : await db.Database.SqlQueryRaw<Guid>("""
            SELECT id AS "Value" FROM memberships WHERE active AND role IN ('Administrator','Manager')
            """).SingleOrDefaultAsync(ct);
        if (db.Actor == Guid.Empty) return Results.Forbid();
        if (ctx.GetEndpoint()!.Metadata.GetMetadata<BookingOperation>() is { } operation)
        {
            var response = await ProtectedBooking(invocation, next, db, operation, ct);
            if (response is IValueHttpResult { Value: Confirmation }) await tx.CommitAsync(ct);
            return response;
        }

        Guid key = default;
        var fingerprint = "";
        if (write)
        {
            if (!Guid.TryParse(ctx.Request.Headers["Idempotency-Key"], out key) || key == Guid.Empty)
                return Results.BadRequest();
            var payload = invocation.Arguments.Where(a => a is not DeskDb and not CancellationToken and not HttpContext and not IConfiguration);
            fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { ctx.Request.Method, Path = ctx.Request.Path.Value, payload })));
            var previous = await db.Set<DeskRequest>().SingleOrDefaultAsync(r => r.Id == key, ct);
            if (previous != null)
                return previous.Actor == db.Actor && previous.Fingerprint == fingerprint
                    ? previous.Transition == null ? Results.Ok(new Receipt(previous.ResultId)) : Results.Ok(JsonSerializer.Deserialize<TransitionReceipt>(previous.Transition)) : Results.Conflict();
        }
        if (ctx.GetEndpoint()!.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName is "FieldChange" or "AttachPhoto")
            ctx.Response.OnCompleted(() => { foreach (var path in db.PendingFiles) File.Delete(path); return Task.CompletedTask; });
        var result = await next(invocation);
        if (write && result is not IValueHttpResult { Value: Receipt }) return result;
        if (write && result is IValueHttpResult { Value: Receipt receipt })
        {
            var action = ctx.GetEndpoint()!.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName;
            TransitionReceipt? transition = null;
            if (action == "TransitionTicket")
            {
                var ticket = db.Tickets.Local.Single(t => t.Id == receipt.Id);
                transition = new(ticket.Id, ticket.Version, ticket.Actions);
                result = Results.Ok(transition);
            }
            db.Add(new DeskRequest(tenant, key, db.Actor, fingerprint, receipt.Id, transition == null ? null : JsonSerializer.Serialize(transition)));
            await db.SaveChangesAsync(ct);
            if (finance) await db.Database.ExecuteSqlInterpolatedAsync($"SELECT finance_event({action},{receipt.Id})", ct);
            else if (!personal) await db.Database.ExecuteSqlInterpolatedAsync($"SELECT desk_event({action},{receipt.Id})", ct);
            else if (action is not ("FieldChange" or "ResumeFollowUp" or "ConsumeStock")) // field_change records its own event.
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT punch_event({receipt.Id})", ct);
        }
        db.PendingFiles.Clear();
        await tx.CommitAsync(ct);
        return result;
    }

    private static async Task<IResult> CreateCustomer(CustomerInput input, DeskDb db, CancellationToken ct)
    {
        if (!input.Valid()) return Results.BadRequest();
        var phone = CustomerInput.Digits(input.Phone);
        var email = input.Email.Trim().ToLowerInvariant();
        if (!input.ConfirmDuplicate && await db.Customers.AnyAsync(c =>
            (phone != "" && c.Phone == phone) || (email != "" && c.Email == email), ct))
            return Results.Problem(statusCode: 409, title: "Matching contact exists. Confirm to share contact details.");
        var tenant = db.Tenant!.Value;
        var id = Guid.NewGuid();
        db.Add(new Customer(tenant, id, input.Name.Trim(), input.Contact.Trim(), phone, email,
            input.Preference, input.Billing.Trim(), false, 1));
        await db.SaveChangesAsync(ct);
        foreach (var s in input.Sites)
            db.Add(new Site(tenant, Guid.NewGuid(), id, s.Name.Trim(), s.Address.Trim(), 1));
        return Results.Ok(new Receipt(id));
    }

    private static async Task<CustomerView[]> Search(string? query, DeskDb db, CancellationToken ct)
    {
        var term = query?.Trim().ToLowerInvariant() ?? "";
        var digits = CustomerInput.Digits(term);
        var rows = await db.Customers.Where(c => c.Name.ToLower().Contains(term) ||
            c.Email.Contains(term) || db.Tickets.Any(t => t.CustomerId == c.Id && t.Reference.ToLower() == term) || (digits != "" && c.Phone.Contains(digits)))
            .OrderBy(c => c.Name).ThenBy(c => c.Id).Take(50).ToArrayAsync(ct);
        var ids = rows.Select(c => c.Id).ToArray();
        var sites = await db.Sites.Where(s => ids.Contains(s.CustomerId)).OrderBy(s => s.Name).ToArrayAsync(ct);
        return rows.Select(c => new CustomerView(c, sites.Where(s => s.CustomerId == c.Id).ToArray())).ToArray();
    }

    private static async Task<IResult> EditSite(Guid id, SiteEdit input, DeskDb db, CancellationToken ct)
    {
        if (input.Site is null || !input.Site.Valid()) return Results.BadRequest();
        var site = await db.Sites.SingleOrDefaultAsync(s => s.Id == id, ct);
        if (site is null) return Results.NotFound();
        if (site.Version != input.Version) return Results.StatusCode(412);
        db.Entry(site).CurrentValues.SetValues(site with { Name = input.Site.Name, Address = input.Site.Address, Version = site.Version + 1 });
        return Results.Ok(new Receipt(id));
    }

    private static async Task<IResult> Archive(Guid id, ArchiveRequest input, DeskDb db, CancellationToken ct)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null) return Results.NotFound();
        if (customer.Version != input.Version) return Results.StatusCode(412);
        if (await db.Tickets.AnyAsync(t => t.CustomerId == id && t.State != "Closed" && t.State != "Canceled", ct))
            return Results.Conflict();
        db.Entry(customer).CurrentValues.SetValues(customer with { Archived = true, Version = customer.Version + 1 });
        return Results.Ok(new Receipt(id));
    }
}
public record SiteEdit(SiteInput Site, long Version);
public record ArchiveRequest(long Version);
