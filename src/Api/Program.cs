using Microsoft.EntityFrameworkCore;
var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders().AddJsonConsole();
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Services.AddHealthChecks();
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
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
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
app.UseAuthorization();
app.MapSessions();
app.MapCompanies();
app.MapDesk();
app.MapHub<InboxHub>("/hubs/inbox", options => options.CloseOnAuthenticationExpiration = true).RequireAuthorization();
app.MapHealthChecks("/health/live");
app.MapGet("/api/status", () => new ServiceStatus("ServiceGrid", "online"))
    .WithName("GetStatus");
app.Run();

public record ServiceStatus(string Service, string State);
public partial class Program { }
