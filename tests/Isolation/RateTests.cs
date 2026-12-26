using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
public class RateTests
{
    [Fact]
    public async Task AnonymousFloodDoesNotBlockLiveness()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        for (int i = 0; i < 120; i++) using ((await client.GetAsync("/api/status")).EnsureSuccessStatusCode()) { }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/status")).StatusCode);
        (await client.GetAsync("/health/live")).EnsureSuccessStatusCode();
    }
}
