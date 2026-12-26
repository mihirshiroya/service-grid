using Automation;
using CRM;
using System.Net.Http.Json;
public partial class SessionsTest
{
    [Fact]
    public async Task DailyCatchupIsUnique()
    {
        var tenant = await Create("plan-owner");
        using var desk = Client(true, "plan-owner", tenant);
        await Prepare(desk);
        const string settings = "/api/v1/settings";
        var profile = await desk.GetFromJsonAsync<Profile>(settings);
        NextKey(desk);
        (await desk.PutAsJsonAsync(settings, profile! with { Support = "plan@example.invalid", Hours = new() { ["Monday"] = "08:00-18:00" } })).EnsureSuccessStatusCode();
        NextKey(desk);
        (await desk.PostAsJsonAsync("/api/v1/customers", Sample)).EnsureSuccessStatusCode();
        var row = Assert.Single((await desk.GetFromJsonAsync<CustomerView[]>("/api/v1/customers"))!);
        var start = new DateOnly(2024, 1, 31);
        var plan = new Plan(tenant, Guid.NewGuid(), row.Customer.Id, row.Sites[0].Id, start, start.AddMonths(2), 1, 0, "Inspection", 0, false);
        Assert.Equal(new[] { start, new DateOnly(2024, 2, 29), new DateOnly(2024, 3, 31) }, plan.Preview);
        NextKey(desk);
        (await desk.PostAsJsonAsync("/api/v1/plans", plan with { Ends = start })).EnsureSuccessStatusCode();
        var id = Assert.Single((await desk.GetFromJsonAsync<AutomationBoard>("/api/v1/automation"))!.Plans).Id;
        foreach (var action in new[] { "pause", "resume", "run", "run" })
        {
            NextKey(desk);
            (await desk.PostAsJsonAsync($"/api/v1/plans/{id}/{action}", new { })).EnsureSuccessStatusCode();
        }
        Assert.Single((await desk.GetFromJsonAsync<Service.Ticket[]>("/api/v1/tickets"))!);
        Assert.Empty(Assert.Single((await desk.GetFromJsonAsync<AutomationBoard>("/api/v1/automation"))!.Plans).Preview);
    }
}
