using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

public partial class SessionsTest : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> factory;
    public SessionsTest(WebApplicationFactory<Program> factory) => this.factory = factory;

    private HttpClient Client(bool? mfa = null, string subject = "shared", Guid? company = null)
    {
        var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        if (mfa is null) return client;
        var options = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get("Cookies");
        var identity = new ClaimsIdentity("Cookies");
        identity.AddClaim(new("iss", "https://example.invalid"));
        identity.AddClaim(new("sub", subject));
        if (company.HasValue) identity.AddClaim(new("company", company.Value.ToString()));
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

    [Theory]
    [InlineData(true, "7fc56270-e7a7-0fa8-1a59-35b72eacbe29", 204)]
    [InlineData(false, "7fc56270-e7a7-0fa8-1a59-35b72eacbe29", 403)]
    [InlineData(false, "9d5ed678-fe57-bcca-6101-40957afab571", 204)]
    [InlineData(true, "11111111-1111-1111-1111-111111111111", 404)]
    public async Task SelectionRequiresMembershipAndAssurance(bool mfa, string company, int status)
    {
        using var client = Client(mfa);
        var rows = await client.GetFromJsonAsync<MembershipView[]>("/api/v1/me/memberships");
        Assert.Equal(2, rows!.Length);
        var choice = new CompanyChoice(Guid.Parse(company));
        const string path = "/api/v1/session/company";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path, choice)).StatusCode);
        var csrf = await client.GetFromJsonAsync<Dictionary<string, string>>("/api/v1/session/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!["token"]);
        var response = await client.PostAsJsonAsync(path, choice);
        Assert.Equal(status, (int)response.StatusCode);
        if (status == 204)
        {
            var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
            Assert.Contains("__Host-ServiceGrid=", cookie);
            Assert.Contains("secure", cookie);
            Assert.Contains("httponly", cookie);
        }
    }

    private static async Task Prepare(HttpClient client)
    {
        var csrf = await client.GetFromJsonAsync<Dictionary<string, string>>("/api/v1/session/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!["token"]);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
    }

    [Fact]
    public async Task CompanyCreationRequiresMfaAndIsIdempotent()
    {
        var input = new SetupCompany("Lotus", "Lotus Ltd");
        const string path = "/api/v1/companies/";
        using var denied = Client(false, "founder");
        await Prepare(denied);
        Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync(path, input)).StatusCode);
        using var client = Client(true, "founder");
        await Prepare(client);
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path, input with { LegalName = "Other" })).StatusCode);
        var rows = await client.GetFromJsonAsync<MembershipView[]>("/api/v1/me/memberships");
        Assert.Equal("Administrator", Assert.Single(rows!).Role);
    }

    private async Task<Guid> Create(string owner)
    {
        using var client = Client(true, owner);
        await Prepare(client);
        var response = await client.PostAsJsonAsync("/api/v1/companies/", new SetupCompany("Example", "Example Ltd"));
        return (await response.Content.ReadFromJsonAsync<CreatedCompany>())!.CompanyId;
    }

    [Fact]
    public async Task InvitationsAreBoundExpiringAndSingleUse()
    {
        var company = await Create("boss");
        using var boss = Client(true, "boss", company);
        await Prepare(boss);
        var response = await boss.PostAsJsonAsync("/api/v1/invitations", new Invite("joiner", "Manager"));
        var invitation = new Accept(company, (await response.Content.ReadFromJsonAsync<Receipt>())!.Id);
        const string path = "/api/v1/invitations/accept";
        using var wrong = Client(true, "expired");
        await Prepare(wrong);
        var expired = new Accept(Guid.Parse("7fc56270-e7a7-0fa8-1a59-35b72eacbe29"), Guid.Parse("00000000-0000-0000-0000-000000000001"));
        Assert.Equal(HttpStatusCode.NotFound, (await wrong.PostAsJsonAsync(path, expired)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await wrong.PostAsJsonAsync(path, invitation)).StatusCode);
        using var joiner = Client(true, "joiner");
        await Prepare(joiner);
        Assert.Equal(HttpStatusCode.OK, (await joiner.PostAsJsonAsync(path, invitation)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await joiner.PostAsJsonAsync(path, invitation)).StatusCode);
    }

    [Fact]
    public async Task ConcurrentRevocationLeavesOneAdministrator()
    {
        var tenant = await Create("lead");
        using var lead = Client(true, "lead", tenant);
        using var peer = Client(true, "peer", tenant);
        await Prepare(lead);
        await Prepare(peer);
        const string path = "/api/v1/employees";
        var original = Assert.Single((await lead.GetFromJsonAsync<Employee[]>(path))!);
        var invite = await lead.PostAsJsonAsync("/api/v1/invitations", new Invite("peer", "Administrator"));
        var accepted = await peer.PostAsJsonAsync("/api/v1/invitations/accept",
            new Accept(tenant, (await invite.Content.ReadFromJsonAsync<Receipt>())!.Id));
        var second = (await accepted.Content.ReadFromJsonAsync<Receipt>())!.Id;
        var edit = new StaffEdit("Administrator", false, 1);
        var responses = await Task.WhenAll(lead.PatchAsJsonAsync($"{path}/{original.Id}", edit),
            peer.PatchAsJsonAsync($"{path}/{second}", edit));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var revoked = responses[0].IsSuccessStatusCode ? lead : peer;
        var remaining = revoked == lead ? peer : lead;
        Assert.Equal(HttpStatusCode.Forbidden, (await revoked.GetAsync(path)).StatusCode);
        var rows = (await remaining.GetFromJsonAsync<Employee[]>(path))!;
        Assert.Single(rows, m => m.Active);
        var inactive = Assert.Single(rows, m => !m.Active);
        var history = Assert.Single((await remaining.GetFromJsonAsync<StaffHistory[]>(path + "/history"))!);
        Assert.Equal(inactive.Id, history.Actor);
        Assert.True(history.Time > DateTime.UtcNow.AddMinutes(-5));
        var change = System.Text.Json.JsonDocument.Parse(history.Details).RootElement;
        Assert.True(change.GetProperty("before").GetProperty("active").GetBoolean());
        Assert.False(change.GetProperty("after").GetProperty("active").GetBoolean());
        var workspace = await remaining.GetFromJsonAsync<Workspace>("/api/v1/workspace");
        Assert.Equal(tenant, workspace!.Selected);
        Assert.Equal("Example", Assert.Single(workspace.Companies).Name);
        Assert.Empty((await revoked.GetFromJsonAsync<Workspace>("/api/v1/workspace"))!.Companies);
        Assert.Equal(HttpStatusCode.PreconditionFailed,
            (await remaining.PatchAsJsonAsync($"{path}/{inactive.Id}", edit)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await remaining.PatchAsJsonAsync($"{path}/{Guid.NewGuid()}", edit)).StatusCode);
    }

    [Fact]
    public async Task CompanySettingsAreVersionedAndIsolated()
    {
        var tenant = await Create("settings-owner");
        using var admin = Client(true, "settings-owner", tenant);
        using var outsider = Client(true, "outsider", tenant);
        await Prepare(admin);
        const string path = "/api/v1/settings";
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.GetAsync(path)).StatusCode);
        var profile = await admin.GetFromJsonAsync<Profile>(path);
        Assert.Equal("Asia/Kolkata", profile!.Timezone);
        var edit = profile with
        {
            Support = "help@example.invalid",
            Accent = "#ffffff",
            Hours = new() { ["Monday"] = "09:00-17:00" },
            Holidays = [new DateOnly(2027, 1, 1)]
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(path, edit with { Accent = "red" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync(path, edit)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await admin.PutAsJsonAsync(path, edit)).StatusCode);
        var saved = await admin.GetFromJsonAsync<Profile>(path);
        Assert.Equal("09:00-17:00", saved!.Hours["Monday"]);
        Assert.Equal(edit.Holidays, saved.Holidays);
        Assert.Equal(2, saved.Version);
    }
}
