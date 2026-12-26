using System.Net.Http.Json;

public partial class SessionsTest
{
    [Fact]
    public async Task FounderOnboardsThroughHttpWithoutPreselectedTenant()
    {
        using var admin = Client(true, "new-founder");
        await Prepare(admin);
        Assert.Empty((await admin.GetFromJsonAsync<Workspace>("/api/v1/workspace"))!.Companies);
        var created = await admin.PostAsJsonAsync("/api/v1/companies/", new SetupCompany("Branch", "Branch Ltd"));
        var company = (await created.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CreatedCompany>())!.CompanyId;
        var selected = await admin.PostAsJsonAsync("/api/v1/session/company", new CompanyChoice(company));
        selected.EnsureSuccessStatusCode();
        // The test client started with a manually supplied sign-in cookie. Use the server's new cookie.
        admin.DefaultRequestHeaders.Remove("Cookie");
        var workspace = (await admin.GetFromJsonAsync<Workspace>("/api/v1/workspace"))!;
        Assert.Equal(company, workspace.Selected);
        Assert.Equal("Administrator", Assert.Single(workspace.Companies).Role);
        const string settings = "/api/v1/settings";
        var profile = (await admin.GetFromJsonAsync<Profile>(settings))!;
        NextKey(admin);
        (await admin.PutAsJsonAsync(settings, profile with { Support = "branch@example.invalid", Hours = new() { ["Monday"] = "09:00-17:00" } })).EnsureSuccessStatusCode();
        Assert.Equal("09:00-17:00", (await admin.GetFromJsonAsync<Profile>(settings))!.Hours["Monday"]);
        var employee = await AddTech(admin, "new-hire");
        Assert.Contains((await admin.GetFromJsonAsync<Employee[]>("/api/v1/employees"))!, e => e.Id == employee && e.Active);
    }
}
