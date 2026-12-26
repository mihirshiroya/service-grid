using System.Net;
using System.Net.Http.Json;
using CRM;
using Service;
using Scheduling;
using Workforce;

public partial class SessionsTest
{
    private const string Jobs = "/api/v1/tickets/";
    private const string Agenda = "/api/v1/me/visits";

    private async Task<Guid> RosterTech(HttpClient client, string subject)
    {
        var id = await AddTech(client, subject);
        NextKey(client);
        var roster = new Roster(subject, [new("HVAC", null)], ["North"],
            Enum.GetValues<DayOfWeek>().Select(day => new Shift(day, new(8, 0), new(18, 0), [])).ToArray());
        (await client.PutAsJsonAsync("/api/v1/technicians/" + id, new PlanInput(roster, 0))).EnsureSuccessStatusCode();
        return id;
    }

    private static async Task<Guid> Triage(HttpClient client, CustomerView customer, int site = 0)
    {
        NextKey(client);
        var input = new Intake(customer.Customer.Id, customer.Sites[site].Id, "Phone", "Leak", "AC", "High", "HVAC", 60, false);
        var response = await client.PostAsJsonAsync(Jobs, input);
        var id = (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Receipt>())!.Id;
        NextKey(client);
        (await client.PostAsJsonAsync(Jobs + id + "/transitions", new TicketChange(1, "Triage", "HVAC"))).EnsureSuccessStatusCode();
        return id;
    }

    [Fact]
    public async Task ParallelBookingsAndAtomicReassignment()
    {
        var tenant = await Create("dispatcher");
        using var manager = Client(true, "dispatcher", tenant);
        using var rival = Client(true, "dispatcher", tenant);
        await Prepare(manager);
        await Prepare(rival);
        var first = await RosterTech(manager, "first-tech");
        var second = await RosterTech(manager, "second-tech");
        using var original = Client(false, "first-tech", tenant);
        using var replacement = Client(false, "second-tech", tenant);
        const string settings = "/api/v1/settings";
        var profile = await manager.GetFromJsonAsync<Profile>(settings);
        (await manager.PutAsJsonAsync(settings, profile! with
        {
            Support = "dispatch@example.invalid",
            Hours = new() { ["Monday"] = "08:00-18:00" }
        })).EnsureSuccessStatusCode();
        NextKey(manager);
        (await manager.PostAsJsonAsync("/api/v1/customers", Sample)).EnsureSuccessStatusCode();
        var customer = Assert.Single((await manager.GetFromJsonAsync<CustomerView[]>("/api/v1/customers"))!);
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(2).AddHours(4), TimeSpan.Zero);
        var book = new Booking(first, start, start.AddHours(1), 2, "North");
        var confirmed = new List<Confirmation>();
        for (var i = 0; i < 20; i++)
        {
            var a = await Triage(manager, customer);
            var b = await Triage(manager, customer);
            NextKey(manager);
            NextKey(rival);
            var slot = book with { StartsAt = start.AddDays(i), EndsAt = start.AddDays(i).AddHours(1) };
            var urls = new[] { Jobs + a + "/visits", Jobs + b + "/visits" };
            var clients = new[] { manager, rival };
            var results = await Task.WhenAll(clients.Select((c, n) => c.PostAsJsonAsync(urls[n], slot)));
            var success = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
            var winner = Array.IndexOf(results, success);
            var retry = await clients[winner].PostAsJsonAsync(urls[winner], slot);
            Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
            Assert.Equal(await success.Content.ReadAsStringAsync(), await retry.Content.ReadAsStringAsync());
            confirmed.Add((await success.Content.ReadFromJsonAsync<Confirmation>())!);
            Assert.Equal(HttpStatusCode.Conflict, (await clients[winner].PostAsJsonAsync(urls[winner], slot with { TechnicianId = second })).StatusCode);
            var loser = await manager.GetFromJsonAsync<Ticket>(Jobs + (winner == 0 ? b : a));
            Assert.Equal("Triaged", loser!.State);
            Assert.Equal(2, loser.Version);
        }
        var visit = confirmed[0].Visit;
        var slots = $"/api/v1/availability?area=North&skill=HVAC&duration=60&from={start:yyyy-MM-dd}&through={start:yyyy-MM-dd}";
        var ranked = (await manager.GetFromJsonAsync<Availability[]>(slots))!;
        Assert.Equal(second, ranked[0].Employee);
        Assert.Equal(2, ranked[1].Windows.Length);
        Assert.Equal(start, ranked[1].Windows[0].End);
        Assert.Equal(start.AddHours(1), ranked[1].Windows[1].Start);
        var free = (await manager.GetFromJsonAsync<Availability[]>(slots + "&moving=" + visit.Id))!;
        Assert.All(free, r => Assert.Single(r.Windows));
        Assert.True(free[0].Employee.CompareTo(free[1].Employee) < 0);
        Assert.All((await manager.GetFromJsonAsync<Availability[]>(slots.Replace("HVAC", "HVAC,Plumbing")))!,
            r => Assert.Empty(r.Windows));
        var path = "/api/v1/visits/" + visit.Id;
        NextKey(manager);
        var patch = book with { VisitVersion = 1, TicketVersion = 3 };
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await manager.PatchAsJsonAsync(path, patch with { VisitVersion = 9 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PatchAsJsonAsync(path, patch with
        {
            StartsAt = start.AddDays(1),
            EndsAt = start.AddDays(1).AddHours(1)
        })).StatusCode);
        for (var i = 0; i < confirmed.Count; i++)
        {
            var source = confirmed[i].Visit;
            var occupied = confirmed[(i + 1) % confirmed.Count].Visit;
            NextKey(manager);
            var url = "/api/v1/visits/" + source.Id;
            var move = patch with { StartsAt = occupied.StartsAt, EndsAt = occupied.EndsAt };
            Assert.Equal(HttpStatusCode.Conflict, (await manager.PatchAsJsonAsync(url, move)).StatusCode);
            Assert.Equal(source, await manager.GetFromJsonAsync<Visit>(url));
        }
        var detail = (await original.GetFromJsonAsync<FieldVisit[]>(Agenda))!.First();
        Assert.Equal("Maya", detail.Details.Contact);
        Assert.Equal("Leak", detail.Details.Issue);
        Assert.DoesNotContain("Office", await original.GetStringAsync(Agenda));
        var saved = await original.GetFromJsonAsync<Visit[]>(Agenda);
        Assert.Equal(20, saved!.Length);
        Assert.Equal(visit, saved[0]);
        (await manager.PatchAsJsonAsync(path, patch with { TechnicianId = second })).EnsureSuccessStatusCode();
        Assert.DoesNotContain((await original.GetFromJsonAsync<Visit[]>(Agenda))!, v => v.Id == visit.Id);
        Assert.Equal(visit.Id, Assert.Single((await replacement.GetFromJsonAsync<Visit[]>(Agenda))!).Id);
        var boardUrl = $"/api/v1/dispatch?from={start:yyyy-MM-dd}&days=7";
        var board = await manager.GetFromJsonAsync<DispatchBoard>(boardUrl);
        Assert.Equal(7, board!.Jobs.Count(j => j.Visit != null));
        Assert.Equal(20, board.Jobs.Count(j => j.Visit == null));
        Assert.Equal(HttpStatusCode.Forbidden, (await original.GetAsync(boardUrl)).StatusCode);
        using var other = Client(true, "elsewhere", await Create("elsewhere"));
        Assert.Empty((await other.GetFromJsonAsync<DispatchBoard>(boardUrl))!.Jobs);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        NextKey(manager);
        (await manager.PostAsJsonAsync($"/api/v1/technicians/{second}/leave", new Window(start, start.AddHours(1)))).EnsureSuccessStatusCode();
        Assert.Empty((await replacement.GetFromJsonAsync<Visit[]>(Agenda))!);
        var flag = Assert.Single((await manager.GetFromJsonAsync<DispatchBoard>(boardUrl))!.Jobs, j => j.Visit?.ReassignReason != null);
        Assert.Equal("Approved leave", flag.Visit!.ReassignReason);
        NextKey(manager);
        (await manager.PatchAsJsonAsync(path, patch with { VisitVersion = flag.Visit.Version, TicketVersion = flag.TicketVersion })).EnsureSuccessStatusCode();
        Assert.DoesNotContain((await manager.GetFromJsonAsync<DispatchBoard>(boardUrl))!.Jobs, j => j.Visit?.ReassignReason != null);
        NextKey(manager);
        (await manager.PatchAsJsonAsync($"/api/v1/employees/{first}", new StaffEdit("Technician", false, 1))).EnsureSuccessStatusCode();
        Assert.Equal(20, (await manager.GetFromJsonAsync<DispatchBoard>(boardUrl))!.Jobs.Count(j => j.Visit?.ReassignReason == "Technician access revoked"));
        Assert.Equal(HttpStatusCode.Forbidden, (await original.GetAsync(Agenda)).StatusCode);

        // Leave either wins first or flags a committed visit. Never expose a conflicting job.
        for (var i = 0; i < 20; i++)
        {
            var job = await Triage(manager, customer);
            var date = start.AddDays(30 + i);
            var slot = book with { TechnicianId = second, StartsAt = date, EndsAt = date.AddHours(1) };
            NextKey(manager);
            NextKey(rival);
            var responses = await Task.WhenAll(manager.PostAsJsonAsync(Jobs + job + "/visits", slot),
                rival.PostAsJsonAsync($"/api/v1/technicians/{second}/leave", new Window(date, slot.EndsAt)));
            responses[1].EnsureSuccessStatusCode();
            if (responses[0].StatusCode == HttpStatusCode.Created)
            {
                var created = await responses[0].Content.ReadFromJsonAsync<Confirmation>();
                var current = await manager.GetFromJsonAsync<Visit>("/api/v1/visits/" + created!.Visit.Id);
                Assert.Equal("Approved leave", current!.ReassignReason);
            }
            else Assert.Equal(HttpStatusCode.Conflict, responses[0].StatusCode);
            Assert.Empty((await replacement.GetFromJsonAsync<Visit[]>(Agenda))!);
        }
        await RaceDatabaseInserts(tenant, second, visit.TicketId, start.AddDays(60));
    }

    // Two real PostgreSQL sessions bypass the API advisory lock. Each pair starts
    // from open transactions, and each winner commits before awaiting its peer.
    private static async Task RaceDatabaseInserts(Guid tenant, Guid tech, Guid ticket, DateTimeOffset first)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid");
        await using var a = new Npgsql.NpgsqlConnection(connectionString);
        await using var b = new Npgsql.NpgsqlConnection(connectionString);
        await Task.WhenAll(a.OpenAsync(), b.OpenAsync());
        Assert.NotEqual(a.ProcessID, b.ProcessID);
        for (var i = 0; i < 20; i++)
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var ready = 0;
            async Task<bool> Attempt(Npgsql.NpgsqlConnection conn, bool retry = false)
            {
                await using var tx = await conn.BeginTransactionAsync();
                await using var scope = new Npgsql.NpgsqlCommand("""
                    SELECT set_config('app.issuer','https://example.invalid',true),
                        set_config('app.subject','dispatcher',true),set_config('app.tenant_id',$1,true)
                    """, conn, tx);
                scope.Parameters.AddWithValue(tenant.ToString());
                await scope.ExecuteNonQueryAsync();
                await using var cmd = new Npgsql.NpgsqlCommand("""
                    INSERT INTO visits(tenant_id,id,ticket_id,technician_id,starts_at,ends_at,buffer_minutes,area,address,status,version)
                    VALUES($1,gen_random_uuid(),$2,$3,$4,$5,0,'North','Test','Booked',1)
                    """, conn, tx);
                cmd.Parameters.AddWithValue(tenant);
                cmd.Parameters.AddWithValue(ticket);
                cmd.Parameters.AddWithValue(tech);
                cmd.Parameters.AddWithValue(first.AddDays(i));
                cmd.Parameters.AddWithValue(first.AddDays(i).AddHours(1));
                if (!retry && Interlocked.Increment(ref ready) == 2) gate.SetResult();
                await gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
                try
                {
                    await cmd.ExecuteNonQueryAsync();
                    await tx.CommitAsync();
                    return true;
                }
                // Concurrent GiST checks can deadlock. Retry the identical interval and
                // still require a named exclusion violation for the losing transaction.
                catch (Npgsql.PostgresException ex) when (!retry && ex.SqlState == "40P01")
                {
                    await tx.RollbackAsync();
                    return await Attempt(conn, true);
                }
                catch (Npgsql.PostgresException ex) when (ex.SqlState == "23P01" && ex.ConstraintName == "visit_no_overlap")
                {
                    return false;
                }
            }
            var wins = await Task.WhenAll(Attempt(a), Attempt(b));
            Assert.NotEqual(wins[0], wins[1]);
        }
    }
}
