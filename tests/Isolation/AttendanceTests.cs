using Workforce;
using System.Net;
using System.Net.Http.Json;

public partial class SessionsTest
{
    private async Task<Guid> CurrentShift(HttpClient manager, string subject)
    {
        var id = await AddTech(manager, subject);
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime;
        var start = local.AddHours(-1);
        var shift = new Shift(start.DayOfWeek, new(start.Hour, start.Minute), new(local.AddHours(1).Hour, local.Minute), []);
        var plan = new PlanInput(new Roster(subject, [], [], [shift]), 0);
        NextKey(manager);
        (await manager.PutAsJsonAsync("/api/v1/technicians/" + id, plan)).EnsureSuccessStatusCode();
        return id;
    }

    [Fact]
    public async Task OneSessionPerShiftWithSafeRetriesAndPersonalVisibility()
    {
        var tenant = await Create("timekeeper");
        using var manager = Client(true, "timekeeper", tenant);
        await Prepare(manager);
        var id = await CurrentShift(manager, "puncher");
        await AddTech(manager, "peer-tech");
        using var tech = Client(false, "puncher", tenant);
        using var peer = Client(false, "peer-tech", tenant);
        await Prepare(tech);
        const string path = "/api/v1/attendance";
        const string punches = path + "/punches";
        var results = await Task.WhenAll(tech.PostAsJsonAsync(punches, new Punch("In")), tech.PostAsJsonAsync(punches, new Punch("In")));
        foreach (var result in results) result.EnsureSuccessStatusCode();
        NextKey(tech);
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsJsonAsync(punches, new Punch("In"))).StatusCode);
        Assert.Empty((await peer.GetFromJsonAsync<AttendanceView>(path + "/me"))!.Records);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/customers")).StatusCode);
        var row = Assert.Single((await manager.GetFromJsonAsync<AttendanceView>(path))!.Records);
        Assert.Equal(id, row.Employee);
        Assert.Null(row.PunchedOut);
        (await tech.PostAsJsonAsync(punches, new Punch("Out"))).EnsureSuccessStatusCode();
        NextKey(tech);
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsJsonAsync(punches, new Punch("In"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await tech.PostAsJsonAsync(punches, new Punch("Out"))).StatusCode);
        Assert.NotNull(Assert.Single((await tech.GetFromJsonAsync<AttendanceView>(path + "/me"))!.Records).PunchedOut);
    }
}
