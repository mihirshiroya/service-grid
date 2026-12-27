using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;

public class TransportTests
{
    private static WebApplicationFactory<Program> Staging(WebApplicationFactory<Program> host, string options) =>
        host.WithWebHostBuilder(builder => builder.UseEnvironment("Staging")
            .UseSetting("ConnectionStrings:ServiceGrid", "Host=db.example.invalid;" + options));

    [Theory]
    [InlineData("SSL Mode=Prefer")]
    [InlineData("SSL Mode=Require")]
    [InlineData("SSL Mode=VerifyFull;Include Error Detail=true")]
    [InlineData("SSL Mode=VerifyFull;Log Parameters=true")]
    public void RefuseUnsafeDatabaseConfiguration(string options)
    {
        using var host = new WebApplicationFactory<Program>();
        using var app = Staging(host, options);
        var error = Assert.Throws<InvalidOperationException>(() => app.CreateClient());
        Assert.Contains("VerifyFull", error.Message);
    }

    [Fact]
    public async Task RejectCleartextAndPreventCachingOfProtectedResponses()
    {
        await using var host = new WebApplicationFactory<Program>();
        await using var app = Staging(host, "SSL Mode=VerifyFull");
        using var client = app.CreateClient(new() { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        using var clear = await client.GetAsync("http://service.example.invalid/api/status");
        Assert.Equal(HttpStatusCode.BadRequest, clear.StatusCode);
        using var secure = await client.GetAsync("https://service.example.invalid/api/v1/workspace");
        Assert.Equal(HttpStatusCode.Unauthorized, secure.StatusCode);
        Assert.True(secure.Headers.CacheControl?.NoStore);
        Assert.True(secure.Headers.Contains("Strict-Transport-Security"));
        Assert.Equal("no-referrer", secure.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("nosniff", secure.Headers.GetValues("X-Content-Type-Options").Single());
    }
}
