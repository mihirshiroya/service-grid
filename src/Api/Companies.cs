using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tenancy;

public record SetupCompany(string DisplayName, string LegalName);
public record CreatedCompany(Guid CompanyId);

public static partial class Companies
{
    public static void MapCompanies(this WebApplication app)
    {
        MapStaff(app);
        var api = app.MapGroup("/api/v1/companies").RequireAuthorization();
        api.MapPost("/", async (SetupCompany input, HttpContext ctx, TenancyDb db, IAntiforgery csrf, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(ctx) ||
                !Guid.TryParse(ctx.Request.Headers["Idempotency-Key"], out var key) || key == Guid.Empty ||
                string.IsNullOrWhiteSpace(input.DisplayName) || input.DisplayName.Length > 120 ||
                string.IsNullOrWhiteSpace(input.LegalName) || input.LegalName.Length > 200)
                return Results.BadRequest();
            if (!ctx.User.HasClaim("amr", "mfa")) return Results.Forbid();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await SetContext(ctx, db, null, ct);
            try
            {
                var result = await db.Database.SqlQuery<Guid>($"""
                    SELECT create_company({key},{input.DisplayName.Trim()},{input.LegalName.Trim()}) AS "Value"
                    """).SingleAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(new CreatedCompany(result));
            }
            catch (PostgresException e) when (e.SqlState == "SG409")
            {
                return Results.Conflict();
            }
        }).WithName("CreateCompany").Produces<CreatedCompany>();
    }

    private static Task SetContext(HttpContext ctx, TenancyDb db, Guid? tenant, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT set_config('app.issuer',{ctx.User.FindFirstValue("iss")!},true),
                   set_config('app.subject',{ctx.User.FindFirstValue("sub")!},true),
                   set_config('app.tenant_id',{tenant.ToString()},true),
                   set_config('app.lookup','off',true)
            """, ct);
}
