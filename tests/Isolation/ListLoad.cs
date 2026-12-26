using System.Diagnostics;
using System.Net.Http.Json;
using CRM;
using Npgsql;
using Service;
public partial class SessionsTest
{
    [Fact]
    public async Task HundredConcurrentListsRemainScoped()
    {
        var sessions = new List<(HttpClient Client, Guid Company)>();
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
 SELECT @company::uuid,gen_random_uuid(),@customer,@site,'Test','LOAD-'||n,'Phone','Inspection','AC','High','HVAC',60,'New',now(),now()+n*interval '1 minute',now()+interval '8 days',now(),now(),'{}',1
 FROM generate_series(1,10000) n
 """, connection, tx);
            cmd.Parameters.AddWithValue("company", company.ToString()); cmd.Parameters.AddWithValue("subject", subject); cmd.Parameters.AddWithValue("customer", customer.Customer.Id); cmd.Parameters.AddWithValue("site", customer.Sites[0].Id);
            await cmd.ExecuteNonQueryAsync(); await tx.CommitAsync();
            for (int j = 0; j < 10; j++) sessions.Add((Client(true, subject, company), company));
        }
        var elapsed = await Task.WhenAll(sessions.Select(async s =>
        {
            using var client = s.Client;
            var timer = Stopwatch.StartNew();
            var tickets = await client.GetFromJsonAsync<Ticket[]>("/api/v1/tickets");
            var ms = timer.Elapsed.TotalMilliseconds;
            Assert.Equal(100, tickets!.Length);
            Assert.All(tickets, t => Assert.Equal(s.Company, t.TenantId));
            return ms;
        }));
        var p95 = elapsed.Order().ElementAt(94);
        if (Environment.GetEnvironmentVariable("SG_LIST_TIMING") is string file) await File.WriteAllTextAsync(file, p95.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(p95 < 500, $"List p95 {p95:F1} ms exceeds budget");
    }
}
