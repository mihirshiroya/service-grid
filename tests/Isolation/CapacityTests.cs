using Workforce;
using System.Net;
using System.Net.Http.Json;

public partial class SessionsTest
{
    private async Task<Guid> AddTech(HttpClient manager, string name)
    {
        NextKey(manager);
        var invitation = await manager.PostAsJsonAsync("/api/v1/invitations", new Invite(name, "Technician"));
        var tenant = (await manager.GetFromJsonAsync<Workspace>("/api/v1/workspace"))!.Selected!.Value;
        using var tech = Client(true, name);
        await Prepare(tech);
        var accepted = await tech.PostAsJsonAsync("/api/v1/invitations/accept",
            new Accept(tenant, (await invitation.Content.ReadFromJsonAsync<Receipt>())!.Id));
        return (await accepted.Content.ReadFromJsonAsync<Receipt>())!.Id;
    }

    [Fact]
    public async Task AvailabilityExplainsEveryExcludedTechnician()
    {
        var tenant = await Create("planner");
        using var manager = Client(true, "planner", tenant);
        await Prepare(manager);
        var id = await AddTech(manager, "night");
        await AddTech(manager, "unconfigured");
        var input = new PlanInput(new Roster("Asha", [new("HVAC", null)], ["North"],
            [new(DayOfWeek.Friday, new(22, 0), new(6, 0), [new(new(1, 0), new(2, 0))])]), 0);
        var path = "/api/v1/technicians/" + id;
        NextKey(manager);
        (await manager.PutAsJsonAsync(path, input)).EnsureSuccessStatusCode();
        NextKey(manager);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await manager.PutAsJsonAsync(path, input)).StatusCode);
        const string query = "/api/v1/availability?skill=HVAC&area=North&duration=240&from=2026-01-02&through=2026-01-03";
        var rows = await manager.GetFromJsonAsync<Availability[]>(query);
        Assert.Equal(2, rows!.Length);
        Assert.Single(rows[0].Windows);
        Assert.Equal("Missing technician profile", rows[1].Reason);
        var window = rows[0].Windows[0];
        (await manager.PostAsJsonAsync(path + "/leave", window)).EnsureSuccessStatusCode();
        Assert.Contains((await manager.GetFromJsonAsync<Availability[]>(query))!, r => r.Employee == id && r.Reason == "Approved leave");
        using var other = Client(true, "otherplanner", await Create("otherplanner"));
        await Prepare(other);
        Assert.Empty((await other.GetFromJsonAsync<Availability[]>(query))!);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(path + "/leave", window)).StatusCode);
        using var tech = Client(true, "night", tenant);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync(query)).StatusCode);
    }
}
