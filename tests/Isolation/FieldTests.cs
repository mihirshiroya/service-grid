using System.Net;
using System.Net.Http.Json;
using CRM;
using Service;
using Scheduling;

public partial class SessionsTest
{
    [Fact]
    public async Task TwoVisitsRequireManagerReviewAndRetryOnce()
    {
        var tenant = await Create("field-admin");
        using var desk = Client(true, "field-admin", tenant);
        await Prepare(desk);
        var employee = await RosterTech(desk, "field-tech");
        await RosterTech(desk, "field-other");
        using var tech = Client(false, "field-tech", tenant);
        using var other = Client(false, "field-other", tenant);
        await Prepare(tech);
        await Prepare(other);
        const string settings = "/api/v1/settings";
        var profile = await desk.GetFromJsonAsync<Profile>(settings);
        NextKey(desk);
        (await desk.PutAsJsonAsync(settings, profile! with { Support = "field@example.invalid", Hours = new() { ["Monday"] = "08:00-18:00" } })).EnsureSuccessStatusCode();
        NextKey(desk);
        (await desk.PostAsJsonAsync("/api/v1/customers", Sample)).EnsureSuccessStatusCode();
        var ticket = await Triage(desk, Assert.Single((await desk.GetFromJsonAsync<CustomerView[]>("/api/v1/customers"))!));
        var path = Jobs + ticket;
        for (int i = 0; i < 2; i++)
        {
            var current = (await desk.GetFromJsonAsync<Ticket>(path))!;
            var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(i + 2).AddHours(4), TimeSpan.Zero);
            NextKey(desk);
            (await desk.PostAsJsonAsync(path + "/visits", new Booking(employee, start, start.AddHours(1), current.Version, "North"))).EnsureSuccessStatusCode();
            var visit = Assert.Single((await tech.GetFromJsonAsync<FieldVisit[]>(Agenda))!);
            var url = Agenda + "/" + visit.Id + "/transitions";
            NextKey(other);
            Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(url, new Work(1, "En route"))).StatusCode);
            NextKey(tech);
            Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsJsonAsync(url, new Work(1, "Completed", "Skip", 1, "", true))).StatusCode);
            (await tech.PostAsJsonAsync(url, new Work(1, "En route"))).EnsureSuccessStatusCode();
            NextKey(tech);
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await tech.PostAsJsonAsync(url, new Work(1, "On site"))).StatusCode);
            (await tech.PostAsJsonAsync(url, new Work(2, "On site"))).EnsureSuccessStatusCode();
            NextKey(tech);
            Assert.Equal(HttpStatusCode.BadRequest, (await tech.PostAsJsonAsync(url, new Work(3, "Completed", "Repair"))).StatusCode);
            var work = i == 0 ? new Work(3, "Follow-up needed", "Leak", 15, "", false, "Need valve", start) :
                new Work(3, "Completed", "Installed", 20, "Valve x1", true);
            for (int n = 0; n < 2; n++) (await tech.PostAsJsonAsync(url, work)).EnsureSuccessStatusCode();
            var result = (await desk.GetFromJsonAsync<Ticket>(path))!;
            Assert.Equal(i == 0 ? "Waiting" : "In progress", result.State);
            Assert.Equal(i == 1, result.Proposed);
            Assert.Equal(i == 0, result.ReviewAt != null);
            Assert.Empty((await tech.GetFromJsonAsync<FieldVisit[]>(Agenda))!);
        }
        var entries = (await desk.GetFromJsonAsync<Entry[]>(path + "/entries"))!;
        var proposal = Assert.Single(entries, e => e.Kind == "Resolution proposed");
        Assert.Contains("Valve x1", proposal.Body);
        NextKey(desk);
        (await desk.PostAsJsonAsync(path + "/transitions", new TicketChange(proposal.Position, "Resolve", "Verified"))).EnsureSuccessStatusCode();
        Assert.Equal("Resolved", (await desk.GetFromJsonAsync<Ticket>(path))!.State);
    }
}
