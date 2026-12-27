using CRM;
using System.Net;
using System.Net.Http.Json;
public partial class SessionsTest
{
    [Fact]
    public async Task SiteHistoryRequiresDeskRoleAndOnlyReturnsThisSite()
    {
        var tenant = await Create("history-admin");
        using var client = Client(true, "history-admin", tenant);
        await Prepare(client);
        var profile = await client.GetFromJsonAsync<Profile>("/api/v1/settings");
        NextKey(client);
        (await client.PutAsJsonAsync("/api/v1/settings", profile! with { Support = "help@example.invalid", Hours = new() { ["Monday"] = "08:00-18:00" } })).EnsureSuccessStatusCode();
        NextKey(client);
        const string path = "/api/v1/customers";
        (await client.PostAsJsonAsync(path, Sample)).EnsureSuccessStatusCode();
        var row = Assert.Single((await client.GetFromJsonAsync<CustomerView[]>(path))!);
        var first = await Triage(client, row);
        await Triage(client, row, 1);
        var url = $"/api/v1/sites/{row.Sites[0].Id}/history";
        var example = Assert.Single((await client.GetFromJsonAsync<SiteExample[]>(url))!);
        Assert.Equal(first, example.Id);
        Assert.Equal("HVAC", example.Skills);
        using var outsider = Client(true, "history-outside", await Create("history-outside"));
        Assert.Empty((await outsider.GetFromJsonAsync<SiteExample[]>(url))!);
        using var noMfa = Client(false, "history-admin", tenant);
        Assert.Equal(HttpStatusCode.Forbidden, (await noMfa.GetAsync(url)).StatusCode);
        await RosterTech(client, "history-tech");
        using var tech = Client(true, "history-tech", tenant);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync(url)).StatusCode);
    }
}
