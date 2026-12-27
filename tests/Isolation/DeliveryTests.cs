using System.Net;
using System.Net.Http.Json;
using CRM;
using Scheduling;
using Service;
using Npgsql;

public partial class SessionsTest
{
    [Fact]
    public async Task OnlyCurrentWindowIsSentAndRetryNeverRebooks()
    {
        var tenant = await Create("mail-admin");
        using var desk = Client(true, "mail-admin", tenant);
        await Prepare(desk);
        var tech = await RosterTech(desk, "mail-tech");
        const string settings = "/api/v1/settings";
        var profile = await desk.GetFromJsonAsync<Profile>(settings);
        NextKey(desk);
        (await desk.PutAsJsonAsync(settings, profile! with { Support = "help@example.invalid", Hours = new() { ["Monday"] = "08:00-18:00" } })).EnsureSuccessStatusCode();
        NextKey(desk);
        (await desk.PostAsJsonAsync("/api/v1/customers", Sample with { Preference = "Email" })).EnsureSuccessStatusCode();
        var id = await Triage(desk, Assert.Single((await desk.GetFromJsonAsync<CustomerView[]>("/api/v1/customers"))!));
        var path = Jobs + id;
        NextKey(desk);
        (await desk.PostAsJsonAsync(path + "/entries", new TicketChange(2, "Private", "PRIVATE client note"))).EnsureSuccessStatusCode();
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(2).AddHours(4), TimeSpan.Zero);
        NextKey(desk);
        var booking = new Booking(tech, start, start.AddHours(1), 3, "North", Instructions: "PRIVATE");
        var response = await desk.PostAsJsonAsync(path + "/visits", booking);
        var visit = (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Confirmation>())!.Visit;
        var url = "/api/v1/visits/" + visit.Id;
        NextKey(desk);
        (await desk.PatchAsJsonAsync(url, booking with { StartsAt = start.AddHours(1), EndsAt = start.AddHours(2), VisitVersion = 1, TicketVersion = 4 })).EnsureSuccessStatusCode();
        NextKey(desk);
        var cancel = new TicketChange(2, "Cancel", "PRIVATE");
        (await desk.PostAsJsonAsync(url + "/cancel", cancel)).EnsureSuccessStatusCode();
        (await desk.PostAsJsonAsync(url + "/cancel", cancel)).EnsureSuccessStatusCode();
        var history = path + "/deliveries";
        var rows = (await desk.GetFromJsonAsync<Delivery[]>(history))!;
        Assert.Equal(2, rows.Count(d => d.Status == "Suppressed"));
        var queued = Assert.Single(rows, d => d.Status == "Queued");
        Assert.Equal("CancelVisit", queued.Action);
        using var outside = Client(true, "mail-outside", await Create("mail-outside"));
        Assert.Empty((await outside.GetFromJsonAsync<Delivery[]>(history))!);
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
        await connection.OpenAsync();
        Guid? interrupted = null;
        async Task Attempt(string outcome)
        {
            await using var tx = await connection.BeginTransactionAsync();
            await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id',$1,true)", connection, tx);
            cmd.Parameters.AddWithValue(tenant.ToString());
            await cmd.ExecuteNonQueryAsync();
            cmd.Parameters.Clear();
            cmd.CommandText = "SELECT * FROM next_mail()";
            Guid operation;
            await using (var row = await cmd.ExecuteReaderAsync())
            {
                Assert.True(await row.ReadAsync());
                Assert.Equal(queued.Id, row.GetGuid(0));
                operation = row.GetGuid(1);
                Assert.Equal("Visit canceled", row.GetString(3));
                Assert.Contains("10:30", row.GetString(4));
                Assert.Contains("help@example.invalid", row.GetString(4));
                Assert.DoesNotContain("PRIVATE", row.GetString(4));
            }
            if (outcome == "Interrupted")
            {
                interrupted = operation;
                await tx.RollbackAsync();
                await connection.CloseAsync();
                await connection.OpenAsync();
                return;
            }
            if (interrupted != null) { Assert.Equal(interrupted, operation); interrupted = null; }
            cmd.CommandText = "SELECT finish_mail($1,$2)";
            cmd.Parameters.AddWithValue(operation);
            cmd.Parameters.AddWithValue(outcome);
            await cmd.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }
        await Attempt("Interrupted");
        await Attempt("Failed");
        NextKey(desk);
        var retry = "/api/v1/deliveries/" + queued.Id + "/retry";
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await desk.PostAsJsonAsync(retry, new RetryDelivery(1))).StatusCode);
        (await desk.PostAsJsonAsync(retry, new RetryDelivery(2))).EnsureSuccessStatusCode();
        await Attempt("Accepted");
        Assert.Equal("Canceled", (await desk.GetFromJsonAsync<Visit>(url))!.Status);
        Assert.Equal("Triaged", (await desk.GetFromJsonAsync<Ticket>(path))!.State);
        Assert.Single((await desk.GetFromJsonAsync<Delivery[]>(history))!, d => d.Status == "Accepted");
        var before = (await desk.GetFromJsonAsync<Ticket>(path))!;
        NextKey(desk);
        var second = (await desk.PostAsJsonAsync(path + "/visits", booking with { TicketVersion = before.Version })).EnsureSuccessStatusCode();
        var active = (await second.Content.ReadFromJsonAsync<Confirmation>())!;
        NextKey(desk);
        (await desk.PostAsJsonAsync(path + "/transitions", new TicketChange(active.TicketVersion, "Cancel", "Withdrawn"))).EnsureSuccessStatusCode();
        Assert.Equal("Canceled", (await desk.GetFromJsonAsync<Visit>("/api/v1/visits/" + active.Visit.Id))!.Status);
        Assert.Equal("Canceled", (await desk.GetFromJsonAsync<Ticket>(path))!.State);
        Assert.Equal(2, (await desk.GetFromJsonAsync<Delivery[]>(history))!.Count(d => d.Action == "CancelVisit"));
    }
}
