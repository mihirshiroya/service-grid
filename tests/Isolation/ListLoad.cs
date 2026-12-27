using System.Diagnostics;
using System.Net.Http.Json;
using CRM;
using Scheduling;
using Npgsql;
using Service;
public partial class SessionsTest
{
    [Fact]
    public async Task HundredConcurrentListsRemainScoped()
    {
        var sessions = new List<(HttpClient Client, Guid Company, Guid Employee, string Technician, int Day)>();
        var work = new System.Collections.Concurrent.ConcurrentDictionary<HttpClient, Guid>();
        for (int i = 0; i < 10; i++)
        {
            var subject = "list-load-" + i;
            var company = await Create(subject);
            using var owner = Client(true, subject, company);
            await Prepare(owner); NextKey(owner);
            (await owner.PostAsJsonAsync("/api/v1/customers", Sample)).EnsureSuccessStatusCode();
            var customer = Assert.Single((await owner.GetFromJsonAsync<CustomerView[]>("/api/v1/customers"))!);
            await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
            await connection.OpenAsync();
            await using var tx = await connection.BeginTransactionAsync();
            await using var cmd = new NpgsqlCommand("""
 SELECT set_config('app.tenant_id',@company,true),set_config('app.subject',@subject,true),set_config('app.issuer','https://example.invalid',true),set_config('app.lookup','off',true);
 INSERT INTO tickets(tenant_id,id,customer_id,site_id,address,reference,channel,issue,category,priority,skills,duration,state,opened,response_due,resolution_due,warn_at,resolution_warn,policy,version)
 SELECT @company::uuid,gen_random_uuid(),@customer,@site,'Test','LOAD-'||n,'Phone','Inspection','AC','High','HVAC',60,'Triaged',now(),now()+n*interval '1 minute',now()+interval '8 days',now(),now(),'{}',1
 FROM generate_series(1,10000) n
 """, connection, tx);
            cmd.Parameters.AddWithValue("company", company.ToString()); cmd.Parameters.AddWithValue("subject", subject); cmd.Parameters.AddWithValue("customer", customer.Customer.Id); cmd.Parameters.AddWithValue("site", customer.Sites[0].Id);
            await cmd.ExecuteNonQueryAsync(); await tx.CommitAsync();
            var technician = subject + "-field";
            var employee = await RosterTech(owner, technician);
            for (int j = 0; j < 10; j++)
            {
                var manager = subject + "-manager-" + j;
                NextKey(owner);
                var invitation = await owner.PostAsJsonAsync("/api/v1/invitations", new Invite(manager, "Manager"));
                using var invited = Client(true, manager);
                await Prepare(invited);
                (await invited.PostAsJsonAsync("/api/v1/invitations/accept", new Accept(company, (await invitation.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Receipt>())!.Id))).EnsureSuccessStatusCode();
                var session = Client(true, manager, company);
                await Prepare(session);
                sessions.Add((session, company, employee, technician, j));
            }
            await Drain(company);
        }
        var elapsed = await Task.WhenAll(sessions.Select(async s =>
        {
            var client = s.Client;
            var timer = Stopwatch.StartNew();
            var tickets = await client.GetFromJsonAsync<Ticket[]>("/api/v1/tickets");
            var ms = timer.Elapsed.TotalMilliseconds;
            Assert.Equal(100, tickets!.Length);
            Assert.All(tickets, t => Assert.Equal(s.Company, t.TenantId));
            work[client] = tickets[s.Day].Id;
            return ms;
        }));
        var p95 = elapsed.Order().ElementAt(94);
        if (Environment.GetEnvironmentVariable("SG_LIST_TIMING") is string file) await File.WriteAllTextAsync(file, p95.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(2).AddHours(4), TimeSpan.Zero);
        var watch = Stopwatch.StartNew();
        var bookings = await Task.WhenAll(sessions.Select(async s =>
        {
            using var client = s.Client;
            var instant = start.AddDays(s.Day);
            var timer = Stopwatch.StartNew();
            var response = await client.PostAsJsonAsync(Jobs + work[client] + "/visits", new Booking(s.Employee, instant, instant.AddHours(1), 1, "North"));
            response.EnsureSuccessStatusCode();
            return timer.Elapsed.TotalMilliseconds;
        }));
        var alerts = await Task.WhenAll(sessions.GroupBy(s => s.Company).Select(async group =>
        {
            await Drain(group.Key);
            using var tech = Client(false, group.First().Technician, group.Key);
            var notices = (await tech.GetFromJsonAsync<Notice[]>("/api/v1/notifications"))!;
            Assert.Equal(10, notices.Length);
            return await Task.WhenAll(notices.Select(async (notice, index) =>
            {
                await CheckStream(tech, group.Key, index == 0 ? 0 : notices[index - 1].Position, notice.Position);
                return watch.Elapsed.TotalMilliseconds;
            }));
        }));
        var booking = bookings.Order().ElementAt(94);
        var alert = alerts.SelectMany(x => x).Order().ElementAt(94);
        if (Environment.GetEnvironmentVariable("SG_LIST_TIMING") is string output) await File.AppendAllTextAsync(output, $" booking {booking:F1} alert {alert:F1}");
        Assert.True(booking < 1000, $"Booking p95 {booking:F1} ms exceeds budget");
        Assert.True(alert < 5000, $"Alert p95 {alert:F1} ms exceeds budget");
        Assert.True(p95 < 500, $"List p95 {p95:F1} ms exceeds budget");
    }
}
