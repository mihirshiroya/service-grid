using Finance;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using Npgsql;

public partial class SessionsTest
{
    [Fact]
    public async Task ConcurrentInvoicesAreUniqueAndImmutable()
    {
        const string subject = "billing-race";
        var tenant = await Create(subject);
        var rule = factory.Services.GetRequiredService<IConfiguration>().GetSection($"Finance:{tenant}:Rules:0");
        rule["Start"] = "2020-01-01"; rule["End"] = "2099-01-01"; rule["Code"] = "SAMPLE"; rule["Approval"] = "Synthetic"; rule["Rate"] = "18";
        using var a = Client(true, subject, tenant); using var b = Client(true, subject, tenant);
        await Prepare(a); await Prepare(b);
        (await a.PostAsJsonAsync("/api/v1/customers", Sample)).EnsureSuccessStatusCode();
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using var scope = new NpgsqlCommand("""
 SELECT set_config('app.tenant_id',@tenant,true),set_config('app.subject',@subject,true),set_config('app.issuer','https://example.invalid',true),set_config('app.lookup','off',true);
 INSERT INTO tickets(tenant_id,id,customer_id,site_id,address,reference,channel,issue,category,priority,skills,duration,state,opened,response_due,resolution_due,warn_at,resolution_warn,policy,version)
 SELECT tenant_id,gen_random_uuid(),customer_id,id,address,name,'Phone','Inspection','AC','High','HVAC',60,'Resolved',now(),now(),now(),now(),now(),'{}',1 FROM sites
 """, connection, tx);
        scope.Parameters.AddWithValue("tenant", tenant.ToString()); scope.Parameters.AddWithValue("subject", subject);
        await scope.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        var jobs = (await a.GetFromJsonAsync<BillingView>("/api/v1/billing"))!.Jobs;
        Assert.Equal(2, jobs.Length);
        async Task Issue(HttpClient user, Guid id)
        {
            NextKey(user);
            var draft = new Draft(id, "TEST", "FY", "Local", "SAMPLE", 100, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)), "Adjustment", "TEST", "", "Local");
            var response = await user.PostAsJsonAsync("/api/v1/invoices", draft);
            var saved = (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Receipt>())!;
            NextKey(user);
            (await user.PostAsync($"/api/v1/invoices/{saved.Id}/issue", null)).EnsureSuccessStatusCode();
        }
        await Task.WhenAll(Issue(a, jobs[0].Job), Issue(b, jobs[1].Job));
        var rows = (await a.GetFromJsonAsync<BillingView>("/api/v1/billing"))!.Accounts.Select(x => x.Invoice).Where(x => x.Number != null).ToArray();
        Assert.Equal(new long?[] { 1, 2 }, rows.Select(x => x.Number).Order());
        await using var update = new NpgsqlCommand("UPDATE bills SET taxable=1 WHERE id=$1", connection);
        update.Parameters.AddWithValue(rows[0].Id);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync())).SqlState);
    }
}
