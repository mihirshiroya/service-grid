using Inventory;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using CRM;
using Service;
using Scheduling;

public partial class SessionsTest
{
    [Fact]
    public async Task FailedClaimsCannotPublishOrReturnImmediately()
    {
        var tenant = await Create("worker-test");
        await using var connection = new Npgsql.NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using var scope = new Npgsql.NpgsqlCommand("SELECT set_config('app.tenant_id',$1,true)", connection, tx);
        scope.Parameters.AddWithValue(tenant.ToString());
        await scope.ExecuteNonQueryAsync();
        await using var claim = new Npgsql.NpgsqlCommand("SELECT * FROM claim_event()", connection, tx);
        Guid id, token;
        await using (var row = await claim.ExecuteReaderAsync())
        {
            Assert.True(await row.ReadAsync());
            id = row.GetGuid(0);
            token = row.GetGuid(1);
        }
        Assert.Null(await claim.ExecuteScalarAsync());
        await using var fail = new Npgsql.NpgsqlCommand("SELECT fail_event($1,$2,false)", connection, tx);
        fail.Parameters.AddWithValue(id);
        fail.Parameters.AddWithValue(token);
        await fail.ExecuteNonQueryAsync();
        Assert.Null(await claim.ExecuteScalarAsync());
        fail.CommandText = "SELECT publish_event($1,$2)";
        Assert.False((bool)(await fail.ExecuteScalarAsync())!);
    }
    private static async Task Drain(Guid tenant)
    {
        await using var connection = new Npgsql.NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using var scope = new Npgsql.NpgsqlCommand("SELECT set_config('app.tenant_id',$1,true)", connection, tx);
        scope.Parameters.AddWithValue(tenant.ToString());
        await scope.ExecuteNonQueryAsync();
        while (true)
        {
            await using var claim = new Npgsql.NpgsqlCommand("SELECT * FROM claim_event()", connection, tx);
            Guid id, token;
            await using (var row = await claim.ExecuteReaderAsync())
            {
                if (!await row.ReadAsync()) break;
                id = row.GetGuid(0);
                token = row.GetGuid(1);
            }
            await using var publish = new Npgsql.NpgsqlCommand("SELECT publish_event($1,$2)", connection, tx);
            publish.Parameters.AddWithValue(id);
            publish.Parameters.AddWithValue(token);
            Assert.True((bool)(await publish.ExecuteScalarAsync())!);
            Assert.False((bool)(await publish.ExecuteScalarAsync())!);
        }
        await tx.CommitAsync();
    }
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
        NextKey(desk);
        var invited = await desk.PostAsJsonAsync("/api/v1/invitations", new Invite("dispatch-lead", "Manager"));
        using var join = Client(true, "dispatch-lead");
        await Prepare(join);
        (await join.PostAsJsonAsync("/api/v1/invitations/accept", new Accept(tenant, (await invited.Content.ReadFromJsonAsync<Receipt>())!.Id))).EnsureSuccessStatusCode();
        using var dispatch = Client(true, "dispatch-lead", tenant);
        await Prepare(dispatch);
        var customer = Assert.Single((await dispatch.GetFromJsonAsync<CustomerView[]>("/api/v1/customers"))!);
        var ticket = await Triage(dispatch, customer, 1);
        Assert.Equal(customer.Sites[1].Id, (await dispatch.GetFromJsonAsync<Ticket>(Jobs + ticket))!.SiteId);
        Assert.Equal(HttpStatusCode.Forbidden, (await dispatch.GetAsync("/api/v1/reports/cash?csv=true")).StatusCode);
        var path = Jobs + ticket;
        EnableStock(tenant);
        var valve = await StockPost(desk, Valve("Main"));
        await StockPost(desk, new("Opening", valve, 5, "count"));
        for (int i = 0; i < 2; i++)
        {
            var current = (await desk.GetFromJsonAsync<Ticket>(path))!;
            var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(i + 2).AddHours(4), TimeSpan.Zero);
            NextKey(dispatch);
            (await dispatch.PostAsJsonAsync(path + "/visits", new Booking(employee, start, start.AddHours(1), current.Version, "North"))).EnsureSuccessStatusCode();
            await Drain(tenant);
            const string inbox = "/api/v1/notifications";
            var updates = (await tech.GetFromJsonAsync<Notice[]>(inbox))!;
            Assert.Equal(i + 1, updates.Length);
            await CheckStream(tech, tenant, i == 0 ? 0 : updates[0].Position, updates.Last().Position);
            Assert.Empty((await tech.GetFromJsonAsync<Notice[]>(inbox + "?after=" + updates.Last().Position))!);
            Assert.Empty((await other.GetFromJsonAsync<Notice[]>(inbox))!);
            Assert.Equal(HttpStatusCode.Forbidden, (await desk.GetAsync(inbox)).StatusCode);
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
            Assert.Equal(HttpStatusCode.BadRequest, (await tech.PostAsJsonAsync(url, new Work(3, "Completed", "Early", 5, "", true, FinishedAt: start))).StatusCode);
            var invalid = new Work(3, "Completed", "Review", 5, "", true, Photos: [new Photo("image/png", [1, 2])]);
            Assert.Equal(HttpStatusCode.BadRequest, (await tech.PostAsJsonAsync(url, invalid)).StatusCode);
            var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await tech.PostAsJsonAsync(url, invalid with { Photos = [new Photo("image/png", png)] })).StatusCode);
            if (i == 1)
            {
                Assert.Equal(1, Assert.Single((await tech.GetFromJsonAsync<Allocation[]>(Agenda + "/" + visit.Id + "/parts"))!).Quantity);
                Assert.Empty((await other.GetFromJsonAsync<Allocation[]>(Agenda + "/" + visit.Id + "/parts"))!);
                NextKey(tech); for (var n = 0; n < 2; n++) (await tech.PostAsJsonAsync("/api/v1/visits/" + visit.Id + "/consumptions", new StockCommand("Consume", valve, 1, "installed"))).EnsureSuccessStatusCode(); NextKey(tech);
            }
            var work = i == 0 ? new Work(3, "Follow-up needed", "Leak", 15, "", false, "Need valve", start) :
                new Work(3, "Completed", "Installed", 20, "Valve x1", true);
            if (i == 1)
            {
                using var root = new TemporaryEvidence();
                var config = factory.Services.GetRequiredService<IConfiguration>();
                config["Evidence:Root"] = root.Path;
                config["Evidence:Socket"] = root.Path + "/clam";
                using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                listener.Bind(new UnixDomainSocketEndPoint(config["Evidence:Socket"]!));
                listener.Listen(2);
                async Task Scan(bool clean)
                {
                    using var connection = await listener.AcceptAsync();
                    using var stream = new NetworkStream(connection);
                    var buffer = new byte[png.Length + 18];
                    await stream.ReadExactlyAsync(buffer);
                    Assert.Equal(png, buffer[14..^4]);
                    await stream.WriteAsync(clean ? "stream: OK\0"u8.ToArray() : "stream: Malware FOUND\0"u8.ToArray());
                }
                try
                {
                    work = work with { Photos = [new Photo("image/png", png)] };
                    var blocked = Scan(false);
                    Assert.Equal(HttpStatusCode.UnprocessableEntity, (await tech.PostAsJsonAsync(url, work)).StatusCode);
                    await blocked;
                    var scanned = Scan(true);
                    (await tech.PostAsJsonAsync(url, work)).EnsureSuccessStatusCode();
                    await scanned;
                    var photo = Assert.Single((await desk.GetFromJsonAsync<Guid[]>(path + "/evidence"))!);
                    var link = "/api/v1/evidence/" + photo;
                    Assert.Equal(HttpStatusCode.Forbidden, (await desk.GetAsync(link)).StatusCode);
                    var access = (await desk.GetFromJsonAsync<DownloadGrant>(link + "/grant"))!;
                    Assert.InRange(access.Expires, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(2));
                    async Task<HttpResponseMessage> Download(HttpClient client, string url, string token)
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Get, url);
                        request.Headers.Add("X-Evidence-Grant", token);
                        return await client.SendAsync(request);
                    }
                    Assert.Equal(HttpStatusCode.Forbidden, (await Download(desk, link, "invalid")).StatusCode);
                    using var download = await Download(desk, link, access.Token);
                    Assert.Equal(png, await download.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync());
                    Assert.True(download.Headers.CacheControl!.NoStore);
                    Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(link)).StatusCode);
                    using var outside = Client(true, "elsewhere", await Create("elsewhere"));
                    Assert.Equal(HttpStatusCode.NotFound, (await outside.GetAsync(link + "/grant")).StatusCode);
                    Assert.Equal(HttpStatusCode.NotFound, (await Download(outside, link, access.Token)).StatusCode);
                    NextKey(desk);
                    var grantResponse = await desk.PostAsJsonAsync(path + "/grants", new { });
                    var grant = (await grantResponse.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Receipt>())!.Id;
                    var upload = path + "/grants/" + grant;
                    NextKey(desk);
                    var image = new Photo("image/png", png);
                    await Prepare(outside);
                    Assert.Equal(HttpStatusCode.NotFound, (await outside.PostAsJsonAsync(upload, image)).StatusCode);
                    Assert.Equal(HttpStatusCode.BadRequest, (await desk.PostAsJsonAsync(upload, image with { Media = "text/html" })).StatusCode);
                    var intakeScan = Scan(true);
                    (await desk.PostAsJsonAsync(upload, image)).EnsureSuccessStatusCode();
                    await intakeScan;
                    (await desk.PostAsJsonAsync(upload, image)).EnsureSuccessStatusCode();
                    NextKey(desk);
                    Assert.Equal(HttpStatusCode.Conflict, (await desk.PostAsJsonAsync(upload, image)).StatusCode);
                    var images = (await desk.GetFromJsonAsync<Guid[]>(path + "/evidence"))!;
                    Assert.Equal(2, images.Length);
                    var different = "/api/v1/evidence/" + images.Single(value => value != photo);
                    Assert.Equal(HttpStatusCode.Forbidden, (await Download(desk, different, access.Token)).StatusCode);
                }
                finally { config["Evidence:Root"] = null; config["Evidence:Socket"] = null; }
            }
            for (int n = 0; n < 2; n++) (await tech.PostAsJsonAsync(url, work)).EnsureSuccessStatusCode();
            var result = (await desk.GetFromJsonAsync<Ticket>(path))!;
            Assert.Equal(i == 0 ? "Waiting" : "In progress", result.State);
            Assert.Equal(i == 1, result.Proposed);
            Assert.Equal(i == 0, result.ReviewAt != null);
            Assert.Empty((await tech.GetFromJsonAsync<FieldVisit[]>(Agenda))!);
            if (i == 0)
            {
                await StockPost(desk, new StockCommand("Reserve", valve, 1, "faulty valve", ticket, ReviewAt: start));
                await StockPost(desk, new StockCommand("Reserve", valve, 5, "insufficient", ticket, ReviewAt: start), HttpStatusCode.Conflict);
            }
        }
        const string metrics = "/api/v1/pilot/metrics";
        var stats = (await desk.GetFromJsonAsync<PilotMetrics>(metrics))!;
        Assert.Equal((1, 1, 1, 0), (stats.Booked, stats.Completed, stats.SameDay, stats.Backlog));
        Assert.Equal(100d, stats.Percent);
        Assert.True(stats.MedianMinutes >= 0);
        var previous = (await desk.GetFromJsonAsync<PilotMetrics>(metrics + "?through=2020-01-01"))!;
        Assert.Null(previous.Percent); Assert.Null(previous.MedianMinutes);
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync(metrics)).StatusCode);
        var entries = (await desk.GetFromJsonAsync<Entry[]>(path + "/entries"))!;
        var proposal = Assert.Single(entries, e => e.Kind == "Resolution proposed");
        Assert.Contains("Valve x1", proposal.Body);
        NextKey(dispatch);
        (await dispatch.PostAsJsonAsync(path + "/transitions", new TicketChange(entries.First().Position, "Resolve", "Verified"))).EnsureSuccessStatusCode();
        Assert.Equal("Resolved", (await desk.GetFromJsonAsync<Ticket>(path))!.State);
        var stockBook = (await desk.GetFromJsonAsync<StockBook>("/api/v1/stock"))!;
        Assert.Equal((4, 0), (stockBook.Items.Single().OnHand, stockBook.Items.Single().Reserved));
        Assert.Single(stockBook.Ledger, m => m.Kind == "Consume");
        var resolved = (await desk.GetFromJsonAsync<Ticket>(path))!;
        await VerifyMoney(desk, tenant, ticket);
        NextKey(desk);
        var change = new TicketChange(resolved.Version, "Reopen", "Still leaking");
        for (var n = 0; n < 2; n++)
        {
            var response = await desk.PostAsJsonAsync(path + "/transitions", change);
            var receipt = (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TransitionReceipt>())!;
            Assert.Equal(resolved.Version + 1, receipt.Version);
            Assert.Contains("Cancel", receipt.Actions);
        }
        var reopened = (await desk.GetFromJsonAsync<Ticket>(path))!;
        Assert.Equal("Triaged", reopened.State);
        Assert.Equal("Reopened", Assert.Single((await desk.GetFromJsonAsync<Reporting.Report>("/api/v1/reports/first-visit"))!.Rows).Label);
        Assert.Equal(1, (await desk.GetFromJsonAsync<Reporting.Report>("/api/v1/reports/completion"))!.Open);
        Assert.Equal(resolved.ResolutionDue, reopened.ResolutionDue);
        Assert.Equal(resolved.ResponseDue, reopened.ResponseDue);
        Assert.Contains((await desk.GetFromJsonAsync<Entry[]>(path + "/entries"))!, e => e.Id == proposal.Id);
        NextKey(desk);
        var slot = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(6).AddHours(4), TimeSpan.Zero);
        (await desk.PostAsJsonAsync(path + "/visits", new Booking(employee, slot, slot.AddHours(1), reopened.Version, "North"))).EnsureSuccessStatusCode();
        var last = Assert.Single((await tech.GetFromJsonAsync<FieldVisit[]>(Agenda))!);
        NextKey(tech);
        var visitUrl = Agenda + "/" + last.Id + "/transitions";
        (await tech.PostAsJsonAsync(visitUrl, new Work(1, "En route"))).EnsureSuccessStatusCode();
        NextKey(tech);
        (await tech.PostAsJsonAsync(visitUrl, new Work(2, "No access", Reason: "Locked", Review: slot))).EnsureSuccessStatusCode();
        const string followups = "/api/v1/me/followups";
        Assert.Equal(ticket, Assert.Single((await desk.GetFromJsonAsync<Ticket[]>(Jobs.TrimEnd('/') + "?queue=waiting"))!).Id);
        var followup = Assert.Single((await tech.GetFromJsonAsync<FollowUp[]>(followups))!);
        Assert.Empty((await other.GetFromJsonAsync<FollowUp[]>(followups))!);
        NextKey(tech);
        var resume = followups + "/" + followup.TicketId + "/resume";
        Assert.Equal(HttpStatusCode.BadRequest, (await tech.PostAsJsonAsync(resume, new TicketChange(followup.Version, "Resume", ""))).StatusCode);
        (await tech.PostAsJsonAsync(resume, new TicketChange(followup.Version, "Resume", "Remote repair"))).EnsureSuccessStatusCode();
        Assert.Empty((await tech.GetFromJsonAsync<FollowUp[]>(followups))!);
        var resumed = (await desk.GetFromJsonAsync<Ticket>(path))!;
        Assert.Equal("In progress", resumed.State);
        NextKey(desk);
        (await desk.PostAsJsonAsync(path + "/transitions", new TicketChange(resumed.Version, "Resolve", "Remote fix verified"))).EnsureSuccessStatusCode();
        NextKey(desk);
        (await desk.PostAsJsonAsync(path + "/transitions", new TicketChange(resumed.Version + 1, "Close", "Reviewed"))).EnsureSuccessStatusCode();
        NextKey(desk);
        var repeat = new Intake(resolved.CustomerId, resolved.SiteId, "Phone", "Leak", "AC", "High", "HVAC", 60, false, resolved.Id);
        var linked = (await desk.PostAsJsonAsync(Jobs, repeat)).EnsureSuccessStatusCode();
        var newId = (await linked.Content.ReadFromJsonAsync<Receipt>())!.Id;
        Assert.Equal(resolved.Id, (await desk.GetFromJsonAsync<Ticket>(Jobs + newId))!.RepeatOf);
        await VerifyReportCohort(desk, tenant, newId);
        var messages = (await tech.GetFromJsonAsync<Notice[]>("/api/v1/notifications"))!;
        await CheckStream(tech, tenant, messages[^2].Position, messages.Last().Position, async () =>
        {
            NextKey(desk);
            (await desk.PatchAsJsonAsync("/api/v1/employees/" + employee, new StaffEdit("Technician", false, 1))).EnsureSuccessStatusCode();
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await tech.GetAsync("/api/v1/notifications")).StatusCode);
    }
}

file sealed class TemporaryEvidence : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(Path, true);
}
