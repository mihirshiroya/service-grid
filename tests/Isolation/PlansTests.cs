using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Automation;
using CRM;
using System.Net.Http.Json;
public partial class SessionsTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DailyCatchupIsUnique(bool historical)
    {
        var tenant = await Create("plan-owner" + historical);
        using var desk = Client(true, "plan-owner" + historical, tenant);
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
        var future = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        (await desk.PostAsJsonAsync("/api/v1/plans", historical ? plan with { Ends = start } : plan with { Starts = future, Ends = future, LeadDays = 4 })).EnsureSuccessStatusCode();
        var id = Assert.Single((await desk.GetFromJsonAsync<AutomationBoard>("/api/v1/automation"))!.Plans).Id;
        foreach (var action in new[] { "pause", "resume", "run", "run" })
        {
            NextKey(desk);
            (await desk.PostAsJsonAsync($"/api/v1/plans/{id}/{action}", new { })).EnsureSuccessStatusCode();
        }
        Assert.Single((await desk.GetFromJsonAsync<Service.Ticket[]>("/api/v1/tickets"))!);
        Assert.Empty(Assert.Single((await desk.GetFromJsonAsync<AutomationBoard>("/api/v1/automation"))!.Plans).Preview);
        var job = Assert.Single((await desk.GetFromJsonAsync<PendingJob[]>("/api/v1/maintenance/pending"))!);
        if (historical) { Assert.Equal(start, job.Due); return; }
        var url = "/api/v1/maintenance/" + job.Id;
        NextKey(desk); (await desk.PostAsJsonAsync("/api/v1/tickets/" + job.Id + "/transitions", new Service.TicketChange(1, "Triage", "HVAC"))).EnsureSuccessStatusCode();
        var first = await RosterTech(desk, "maintenance-a"); var second = await RosterTech(desk, "maintenance-b");
        var preview = (await desk.GetFromJsonAsync<Suggestion>(url + "/preview?area=North"))!;
        Assert.False(preview.Enabled); Assert.Equal(new[] { first, second }.Min(), preview.Slot!.TechnicianId);
        NextKey(desk); var choice = new DispatchChoice("North", 2);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await desk.PostAsJsonAsync(url + "/assign", choice)).StatusCode);
        factory.Services.GetRequiredService<IConfiguration>()[$"Automation:{tenant}:DispatcherApproved"] = "true";
        for (int i = 0; i < 2; i++) (await desk.PostAsJsonAsync(url + "/assign", choice)).EnsureSuccessStatusCode();
        Assert.Empty((await desk.GetFromJsonAsync<PendingJob[]>("/api/v1/maintenance/pending"))!);
    }
}
