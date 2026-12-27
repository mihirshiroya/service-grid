using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders().AddJsonConsole();
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
if (!builder.Environment.IsDevelopment())
{
    TransportPolicy.ValidateDatabase(builder.Configuration.GetConnectionString("ServiceGrid"));
    builder.Services.AddHsts(o => o.IncludeSubDomains = false);
}
builder.Services.AddHealthChecks();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        if (!context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.StartsWithSegments("/auth"))
            return RateLimitPartition.GetNoLimiter("other");
        var subject = context.User.FindFirst("sub")?.Value;
        var key = subject == null ? "ip:" + context.Connection.RemoteIpAddress : "user:" + context.User.FindFirst("iss")?.Value + "/" + subject;
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = subject == null ? 120 : 600,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});
builder.Services.AddSignalR();
builder.AddSessions();
builder.Services.AddDbContext<DeskDb>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("ServiceGrid")));
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Servers = [];
    return Task.CompletedTask;
}));
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    var problem = context.ProblemDetails;
    problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    problem.Extensions["code"] = problem.Status switch
    {
        404 => "not_found",
        405 => "method_not_allowed",
        _ => "request_failed"
    };
});

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.Use(async (ctx, next) =>
    {
        if (!ctx.Request.IsHttps)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        await next();
    });
}
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/auth")
            || context.Request.Path.StartsWithSegments("/hubs") || context.Request.Path.StartsWithSegments("/signin-oidc"))
            context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Request-ID"] = context.TraceIdentifier;
        if (context.Response.StatusCode is 401 or 403)
        {
            var action = context.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? "Unnamed";
            app.Logger.LogWarning(new EventId(4101, "AccessDenied"),
                "Access denied for {Action} on request {RequestId} with status {Status}",
                action, context.TraceIdentifier, context.Response.StatusCode);
        }
        return Task.CompletedTask;
    });
    if (context.Request.Path.StartsWithSegments("/hubs/inbox") && context.Request.Headers.TryGetValue("Origin", out var origin) && !string.Equals(origin.ToString(), context.Request.Scheme + "://" + context.Request.Host, StringComparison.OrdinalIgnoreCase)) { context.Response.StatusCode = 403; return; }
    await next();
    app.Logger.LogInformation("Request {RequestId} returned {Status}",
        context.TraceIdentifier, context.Response.StatusCode);
});
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapSessions();
app.MapCompanies();
app.MapDesk();
app.MapGateway();
app.MapHub<InboxHub>("/hubs/inbox", options => options.CloseOnAuthenticationExpiration = true).RequireAuthorization();
app.MapHealthChecks("/health/live");
app.MapGet("/api/status", () => new ServiceStatus("ServiceGrid", "online"))
    .WithName("GetStatus");
app.Run();

public record ServiceStatus(string Service, string State);
public partial class Program { }
