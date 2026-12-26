using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

public class SessionsTest : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> factory;
    public SessionsTest(WebApplicationFactory<Program> factory) => this.factory = factory;

    private HttpClient Client(bool? mfa = null)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        if (mfa is null) return client;
        var options = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get("Cookies");
        var identity = new ClaimsIdentity("Cookies");
        identity.AddClaim(new("iss", "https://example.invalid"));
        identity.AddClaim(new("sub", "shared"));
        if (mfa.Value) identity.AddClaim(new("amr", "mfa"));
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), "Cookies");
        client.DefaultRequestHeaders.Add("Cookie", options.Cookie.Name + "=" + options.TicketDataFormat.Protect(ticket));
        return client;
    }

    [Fact]
    public async Task AnonymousAndMissingCsrfAreRejected()
    {
        using var anonymous = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/session/csrf")).StatusCode);
        using var client = Client(true);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/session/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/session/csrf")).StatusCode);
    }
}
