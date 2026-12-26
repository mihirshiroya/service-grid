using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tenancy;

public record Invite(string Subject, string Role);
public record Accept(Guid CompanyId, Guid InvitationId);
public record Receipt(Guid Id);

public static partial class Companies
{
    private static void MapStaff(WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        MapSettings(api);
        api.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            http.Response.Headers.CacheControl = "no-store";
            if (http.Request.Headers.TryGetValue("X-Company-ID", out var expected) &&
                !string.IsNullOrEmpty(expected) && expected.ToString() != http.User.FindFirstValue("company"))
                return Results.Conflict();
            return await next(context);
        });
        api.MapGet("/workspace", async (HttpContext ctx, TenancyDb db, CancellationToken ct) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await SetContext(ctx, db, null, ct);
            var rows = await db.Database.SqlQueryRaw<DirectoryEntry>("""
                SELECT company_id AS "CompanyId",display_name AS "Name",member_role AS "Role" FROM my_companies()
                """).ToArrayAsync(ct);
            await tx.CommitAsync(ct);
            var selected = Guid.TryParse(ctx.User.FindFirstValue("company"), out var id)
                ? rows.SingleOrDefault(r => r.CompanyId == id && (r.Role == "Technician" || ctx.User.HasClaim("amr", "mfa")))
                : null;
            return new Workspace(selected?.CompanyId, rows);
        }).WithName("GetWorkspace");
        api.MapGet("/employees/history", async (HttpContext ctx, TenancyDb db, CancellationToken ct) =>
        {
            if (!ctx.User.HasClaim("amr", "mfa") || !Guid.TryParse(ctx.User.FindFirstValue("company"), out var tenant))
                return Results.Forbid();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await SetContext(ctx, db, tenant, ct);
            try
            {
                var rows = await db.Database.SqlQueryRaw<StaffHistory>("""
                    SELECT event_id AS "Id",changed_by AS "Actor",recorded_at AS "Time",change::text AS "Details"
                    FROM staff_history()
                    """).ToArrayAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(rows);
            }
            catch (PostgresException e) when (e.SqlState == "SG403")
            {
                return Results.Forbid();
            }
        }).WithName("StaffAudit").Produces<StaffHistory[]>();
        api.MapGet("/employees", async (HttpContext ctx, TenancyDb db, CancellationToken ct) =>
        {
            if (!ctx.User.HasClaim("amr", "mfa") || !Guid.TryParse(ctx.User.FindFirstValue("company"), out var tenant))
                return Results.Forbid();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await SetContext(ctx, db, tenant, ct);
            try
            {
                var rows = await db.Database.SqlQueryRaw<Employee>("""
                    SELECT member_id AS "Id",member_role AS "Role",enabled AS "Active",revision AS "Version"
                    FROM staff_list()
                    """).ToArrayAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(rows);
            }
            catch (PostgresException e) when (e.SqlState == "SG403")
            {
                return Results.Forbid();
            }
        }).WithName("ListEmployees").Produces<Employee[]>();
        api.MapPatch("/employees/{id:guid}", (Guid id, StaffEdit input, HttpContext ctx, TenancyDb db, CancellationToken ct) =>
        {
            if (!Enum.GetNames<Role>().Contains(input.Role) || input.Version < 1 || input.Active is null)
                return Task.FromResult(Results.BadRequest());
            return Execute(ctx, db, null, $"""
                SELECT change_staff({id},{input.Role},{input.Active.Value},{input.Version}) AS "Value"
                """, ct);
        }).WithName("ChangeEmployee").Produces<Receipt>();
        api.MapPost("/invitations", (Invite input, HttpContext ctx, TenancyDb db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(input.Subject) || input.Subject.Length > 255 ||
                !Enum.GetNames<Role>().Contains(input.Role) ||
                !Guid.TryParse(ctx.Request.Headers["Idempotency-Key"], out var key) || key == Guid.Empty)
                return Task.FromResult(Results.BadRequest());
            return Execute(ctx, db, null, $"""
                SELECT invite_employee({key},{input.Subject},{input.Role}) AS "Value"
                """, ct);
        }).WithName("InviteEmployee").Produces<Receipt>();
        api.MapPost("/invitations/accept", (Accept input, HttpContext ctx, TenancyDb db, CancellationToken ct) =>
            Execute(ctx, db, input.CompanyId, $"""
                SELECT accept_invite({input.InvitationId}) AS "Value"
                """, ct)).WithName("AcceptInvitation").Produces<Receipt>();
    }

    private static async Task<IResult> Execute(HttpContext ctx, TenancyDb db, Guid? invitationTenant,
        FormattableString query, CancellationToken ct)
    {
        if (!await ctx.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(ctx))
            return Results.BadRequest();
        if (!ctx.User.HasClaim("amr", "mfa")) return Results.Forbid();
        if (!Guid.TryParse(ctx.User.FindFirstValue("company"), out var selected) && invitationTenant is null)
            return Results.Forbid();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await SetContext(ctx, db, invitationTenant ?? selected, ct);
        try
        {
            var id = await db.Database.SqlQuery<Guid>(query).SingleAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new Receipt(id));
        }
        catch (PostgresException e) when (e.SqlState is "SG403" or "SG404" or "SG409" or "SG412" or "23505")
        {
            ctx.RequestServices.GetRequiredService<ILogger<Program>>()
                .LogWarning("Staff operation rejected {Code} {Trace}", e.SqlState, ctx.TraceIdentifier);
            return e.SqlState switch
            {
                "SG403" => Results.Forbid(),
                "SG404" => Results.NotFound(),
                "SG412" => Results.StatusCode(412),
                _ => Results.Conflict()
            };
        }
    }
}

public record Employee(Guid Id, string Role, bool Active, long Version);
public record StaffEdit(string Role, bool? Active, long Version);

public record StaffHistory(Guid Id, Guid Actor, DateTime Time, string Details);
public record DirectoryEntry(Guid CompanyId, string Name, string Role);
public record Workspace(Guid? Selected, DirectoryEntry[] Companies);
