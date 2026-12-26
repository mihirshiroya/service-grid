using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;

public partial class SessionsTest
{
    [Fact]
    public async Task DenialLogContainsActionAndTraceWithoutRecordOrQuery()
    {
        using var logs = new DenialLog();
        using var server = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(logs)));
        using var client = server.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var record = Guid.NewGuid();
        var response = await client.GetAsync($"/api/v1/tickets/{record}?email=private@example.invalid");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var message = Assert.Single(logs.Messages);
        Assert.Contains("GetTicket", message);
        Assert.Contains(response.Headers.GetValues("X-Request-ID").Single(), message);
        Assert.DoesNotContain(record.ToString(), message);
        Assert.DoesNotContain("private@example.invalid", message);
    }
}

file sealed class DenialLog : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Messages { get; } = new();
    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Dispose() { }
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> format)
    {
        if (id.Name == "AccessDenied") Messages.Enqueue(format(state, exception));
    }
}
