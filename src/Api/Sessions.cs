using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Tenancy;

public static class Sessions
{
    private const string Cookie = CookieAuthenticationDefaults.AuthenticationScheme;
    private const string Oidc = OpenIdConnectDefaults.AuthenticationScheme;
    private static bool Configured(IConfiguration config) => new[] { "Authority", "ClientId", "ClientSecret" }.All(k => !string.IsNullOrWhiteSpace(config["Oidc:" + k]));

    public static void AddSessions(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        builder.Services.AddDbContext<TenancyDb>(o => o.UseNpgsql(config.GetConnectionString("ServiceGrid")));
        builder.Services.AddAuthorization();
        builder.Services.AddAntiforgery(o =>
        {
            o.HeaderName = "X-CSRF-TOKEN";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        });
        var auth = builder.Services.AddAuthentication(Cookie).AddCookie(o =>
        {
            o.Cookie.Name = "__Host-ServiceGrid";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = false;
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
        });
        if (!Configured(config)) return;
        auth.AddOpenIdConnect(Oidc, o =>
        {
            o.Authority = config["Oidc:Authority"];
            o.ClientId = config["Oidc:ClientId"];
            o.ClientSecret = config["Oidc:ClientSecret"];
            o.ResponseType = "code";
            o.UsePkce = true;
            o.MapInboundClaims = false;
            // Default claim actions delete the validated issuer after OnTokenValidated.
            // Keep only the session claims explicitly rebuilt by our handler.
            o.ClaimActions.Clear();
            o.SignInScheme = Cookie;
            o.Events.OnTokenValidated = context =>
            {
                var subject = context.Principal?.FindFirstValue("sub");
                if (string.IsNullOrWhiteSpace(subject)) context.Fail("Missing subject");
                else
                {
                    var identity = new ClaimsIdentity(Cookie);
                    identity.AddClaim(new Claim("sub", subject));
                    identity.AddClaim(new Claim("iss", context.SecurityToken.Issuer));
                    if (context.Principal!.HasClaim("amr", "mfa")) identity.AddClaim(new Claim("amr", "mfa"));
                    context.Principal = new ClaimsPrincipal(identity);
                }
                return Task.CompletedTask;
            };
        });
    }

    public static void MapSessions(this WebApplication app)
    {
        app.MapGet("/auth/login", (IConfiguration config) =>
        {
            if (!Configured(config))
                return Results.Problem(statusCode: 503);
            return Results.Challenge(new AuthenticationProperties { RedirectUri = "/" }, [Oidc]);
        }).ExcludeFromDescription();
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        api.MapGet("/session/csrf", (HttpContext ctx, IAntiforgery csrf) =>
            new { token = csrf.GetAndStoreTokens(ctx).RequestToken }).WithName("GetCsrf");
        api.MapPost("/session/logout", async (HttpContext ctx, IAntiforgery csrf) =>
        {
            if (!await csrf.IsRequestValidAsync(ctx)) return Results.BadRequest();
            await ctx.SignOutAsync(Cookie);
            return Results.NoContent();
        }).WithName("Logout");
        api.MapGet("/me/memberships", async (HttpContext ctx, TenancyDb db, CancellationToken ct) =>
        {
            var rows = await Read(ctx, db, null, ct);
            return rows.Select(m => new MembershipView(m.TenantId, m.Role.ToString())).ToArray();
        }).WithName("ListMemberships");

        api.MapPost("/session/company", async (CompanyChoice choice, HttpContext ctx,
            IAntiforgery csrf, TenancyDb db, ILogger<Program> log, CancellationToken ct) =>
        {
            if (!await csrf.IsRequestValidAsync(ctx)) return Results.BadRequest();
            var membership = (await Read(ctx, db, choice.CompanyId, ct)).SingleOrDefault();
            if (membership is null)
            {
                log.LogWarning("Company selection denied {RequestId}", ctx.TraceIdentifier);
                return Results.NotFound();
            }
            if (membership.Role != Role.Technician && !ctx.User.HasClaim("amr", "mfa"))
            {
                log.LogWarning("MFA required {RequestId}", ctx.TraceIdentifier);
                return Results.Forbid();
            }
            var auth = await ctx.AuthenticateAsync(Cookie);
            var identity = new ClaimsIdentity(ctx.User.Identity);
            foreach (var previous in identity.FindAll("company").ToArray()) identity.RemoveClaim(previous);
            identity.AddClaim(new Claim("company", membership.TenantId.ToString()));
            await ctx.SignInAsync(Cookie, new ClaimsPrincipal(identity), auth.Properties);
            return Results.NoContent();
        }).WithName("SelectCompany");
    }

    private static Task<Membership[]> Read(HttpContext ctx, TenancyDb db, Guid? tenant, CancellationToken ct)
        => db.ReadAsync(ctx.User.FindFirstValue("iss")!, ctx.User.FindFirstValue("sub")!, tenant, ct);
}

public record CompanyChoice(Guid CompanyId);
public record MembershipView(Guid CompanyId, string Role);
