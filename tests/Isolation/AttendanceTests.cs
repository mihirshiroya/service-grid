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

    [Fact]
    public async Task MissingPunchesRequireExplicitAuditedCorrection()
    {
        var tenant = Guid.Parse("7fc56270-e7a7-0fa8-1a59-35b72eacbe29");
        using var manager = Client(true, "shared", tenant);
        using var tech = Client(false, "missed", tenant);
        await Prepare(manager);
        await Prepare(tech);
        const string path = "/api/v1/attendance";
        var missingOut = Assert.Single((await manager.GetFromJsonAsync<AttendanceView>(path))!.Records);
        Assert.True(missingOut.MissingOut);
        Assert.Null(missingOut.PunchedOut);
        var missed = Assert.Single((await manager.GetFromJsonAsync<AttendanceReview>(path + "/review"))!.Missing);
        // A new schedule must not erase a completed shift that still needs review.
        var replacement = new PlanInput(new Roster("Example", [], [], []), 1);
        (await manager.PutAsJsonAsync("/api/v1/technicians/" + missed.Employee, replacement)).EnsureSuccessStatusCode();
        NextKey(manager);
        Assert.Equal(missed, Assert.Single((await manager.GetFromJsonAsync<AttendanceReview>(path + "/review"))!.Missing));
        var edit = new Correction(missingOut.Employee, missingOut.ShiftStart, missingOut.PunchedIn, missingOut.ShiftEnd, 1, "");
        const string endpoint = path + "/corrections";
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync(endpoint, edit)).StatusCode);
        edit = edit with { Reason = "Supervisor checked shift log" };
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.PostAsJsonAsync(endpoint, edit)).StatusCode);
        (await manager.PostAsJsonAsync(endpoint, edit)).EnsureSuccessStatusCode();
        NextKey(manager);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await manager.PostAsJsonAsync(endpoint, edit)).StatusCode);
        (await manager.PostAsJsonAsync(endpoint, new Correction(missed.Employee, missed.Start,
            missed.Start, missed.End, 0, "Verified manual timesheet"))).EnsureSuccessStatusCode();
        var review = await manager.GetFromJsonAsync<AttendanceReview>(path + "/review");
        Assert.Empty(review!.Missing);
        var log = Assert.Single(review.Edits, e => e.SessionId == missingOut.Id);
        Assert.Equal(edit.Reason, log.Reason);
        Assert.Null(log.OldOut);
        Assert.Equal(missingOut.ShiftEnd, log.NewOut);
        Assert.NotEqual(Guid.Empty, log.Actor);
        Assert.All((await tech.GetFromJsonAsync<AttendanceView>(path + "/me"))!.Records, r => Assert.False(r.MissingOut));
        using var other = Client(true, "other-review", await Create("other-review"));
        await Prepare(other);
        Assert.Empty((await other.GetFromJsonAsync<AttendanceReview>(path + "/review"))!.Edits);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(endpoint, edit with { Version = 0 })).StatusCode);
    }
}
