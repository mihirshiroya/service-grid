using System.Net.Http.Json;
using Npgsql;
using Reporting;
public partial class SessionsTest
{
    // Run after the two-visit invoice was refunded, reopened, resolved and closed.
    private static async Task VerifyReportCohort(HttpClient desk, Guid tenant, Guid repeat)
    {
        NextKey(desk);
        (await desk.PostAsJsonAsync(Jobs + repeat + "/transitions", new Service.TicketChange(1, "Cancel", "Duplicate request"))).EnsureSuccessStatusCode();
        await using var conn = new NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using var cmd = new NpgsqlCommand("""
        SELECT set_config('app.tenant_id',@tenant,true),set_config('app.subject','field-admin',true),
               set_config('app.issuer','https://example.invalid',true),set_config('app.lookup','off',true);
        INSERT INTO tickets(tenant_id,id,customer_id,site_id,address,reference,channel,issue,category,priority,skills,duration,state,
                            opened,response_due,resolution_due,warn_at,resolution_warn,responded,policy,version)
        SELECT tenant_id,gen_random_uuid(),customer_id,site_id,address,'OVERDUE','Phone','Leak','AC','High','HVAC',60,'New',
               now()-interval '5 hours',now()-interval '3 hours',now()-interval '1 hour',
               now()-interval '4 hours',now()-interval '2 hours',now()-interval '4 hours','{}',1
        FROM tickets WHERE id=@repeat
        """, conn, tx);
        cmd.Parameters.AddWithValue("tenant", tenant.ToString());
        cmd.Parameters.AddWithValue("repeat", repeat);
        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        async Task<Report> Read(string metric) => (await desk.GetFromJsonAsync<Report>($"/api/v1/reports/{metric}?from={DateTime.UtcNow.AddDays(-2):yyyy-MM-dd}"))!;
        var completion = await Read("completion");
        Assert.Equal((1, 1, 2), (completion.Open, completion.Canceled, completion.Eligible));
        Assert.Equal(50m, completion.Total);
        var deadlines = await Read("sla");
        Assert.Equal(2, deadlines.Eligible);
        Assert.Equal(50m, deadlines.Total);
        Assert.Contains(deadlines.Rows, d => d.Label == "Resolution missed");
        var first = await Read("first-visit");
        Assert.Equal("Reopened", Assert.Single(first.Rows).Label);
        Assert.Equal(0m, first.Total);
        var visits = await Read("visits");
        Assert.Equal(1m, visits.Total);
        Assert.NotNull(visits.MedianMinutes);
        Assert.Equal(900m, (await Read("net-billed")).Total);
        Assert.Equal(1062m, (await Read("cash")).Total);
    }
}
