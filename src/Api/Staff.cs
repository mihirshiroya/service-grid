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
        catch (PostgresException e) when (e.SqlState is "SG403" or "SG404" or "SG409" or "23505")
        {
            ctx.RequestServices.GetRequiredService<ILogger<Program>>()
                .LogWarning("Staff operation rejected {Code} {Trace}", e.SqlState, ctx.TraceIdentifier);
            return e.SqlState switch
            {
                "SG403" => Results.Forbid(),
                "SG404" => Results.NotFound(),
                _ => Results.Conflict()
            };
        }
    }
}
