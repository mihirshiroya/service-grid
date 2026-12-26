using Service;
using CRM;
using System.Net;
using System.Net.Http.Json;

public partial class SessionsTest
{
    private static readonly CustomerInput Sample = new("Lotus", "Maya", "98765 43210", "Test@example.invalid",
        "Phone", "Office", [new("North", "North Road"), new("South", "South Road")]);

    private static void NextKey(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("Idempotency-Key");
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
    }

    [Fact]
    public async Task CustomersHaveScopedSitesAndDuplicateWarnings()
    {
        var company = await Create("desk");
        using var client = Client(true, "desk", company);
        await Prepare(client);
        const string path = "/api/v1/customers";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path, Sample with { Phone = "", Email = "" })).StatusCode);
        var created = await client.PostAsJsonAsync(path, Sample);
        created.EnsureSuccessStatusCode();
        NextKey(client);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path, Sample)).StatusCode);
        foreach (var query in new[] { "lotus", "%2B919876543210", "test@example.invalid" })
        {
            var result = Assert.Single((await client.GetFromJsonAsync<CustomerView[]>(path + "?query=" + query))!);
            Assert.Equal(2, result.Sites.Length);
        }
        (await client.PostAsJsonAsync(path, Sample with { ConfirmDuplicate = true })).EnsureSuccessStatusCode();
        var other = await Create("other-desk");
        using var outsider = Client(true, "other-desk", other);
        Assert.Empty((await outsider.GetFromJsonAsync<CustomerView[]>(path))!);
        using var technician = Client(true, "shared", Guid.Parse("9d5ed678-fe57-bcca-6101-40957afab571"));
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task IntakePreservesSiteAndRacesSafely()
    {
        var tenant = await Create("intake");
        using var client = Client(true, "intake", tenant);
        await Prepare(client);
        const string root = "/api/v1";
        const string tickets = root + "/tickets";
        const string customers = root + "/customers";
        var settings = await client.GetFromJsonAsync<Profile>(root + "/settings");
        (await client.PutAsJsonAsync(root + "/settings", settings! with
        {
            Support = "desk@example.invalid",
            Hours = new() { ["Monday"] = "09:00-17:00", ["Friday"] = "09:00-17:00" }
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(customers, Sample)).EnsureSuccessStatusCode();
        var record = Assert.Single((await client.GetFromJsonAsync<CustomerView[]>(customers))!);
        var site = record.Sites[1];
        var input = new Intake(record.Customer.Id, site.Id, "Phone", "Leaking AC", "Repair", "High", "HVAC", 60, false);
        NextKey(client);
        var requests = await Task.WhenAll(client.PostAsJsonAsync(tickets, input), client.PostAsJsonAsync(tickets, input));
        foreach (var response in requests) response.EnsureSuccessStatusCode();
        var id = (await requests[0].Content.ReadFromJsonAsync<Receipt>())!.Id;
        Assert.Equal(id, (await requests[1].Content.ReadFromJsonAsync<Receipt>())!.Id);
        var row = Assert.Single((await client.GetFromJsonAsync<Ticket[]>(tickets + "?queue=unassigned"))!);
        Assert.Equal("SG-00001", row.Reference);
        Assert.Single((await client.GetFromJsonAsync<CustomerView[]>(customers + "?query=" + row.Reference))!);
        NextKey(client);
        var archive = customers + "/" + record.Customer.Id + "/archive";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(archive, new ArchiveRequest(1))).StatusCode);
        (await client.PatchAsJsonAsync(root + "/sites/" + site.Id, new SiteEdit(new("South", "Moved"), 1))).EnsureSuccessStatusCode();
        var url = tickets + "/" + id;
        Assert.Equal("South Road", (await client.GetFromJsonAsync<Ticket>(url))!.Address);
        Assert.Equal("Moved", (await client.GetFromJsonAsync<CustomerView[]>(customers))![0].Sites[1].Address);
        var otherTenant = await Create("unrelated");
        using var outsider = Client(true, "unrelated", otherTenant);
        await Prepare(outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(url + "/entries")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PostAsJsonAsync(url + "/transitions", new TicketChange(1, "Triage", "AC"))).StatusCode);
        NextKey(client);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url + "/transitions", new TicketChange(1, "Closed", "skip"))).StatusCode);
        (await client.PostAsJsonAsync(url + "/transitions", new TicketChange(1, "Triage", "AC"))).EnsureSuccessStatusCode();
        NextKey(client);
        (await client.PostAsJsonAsync(url + "/entries", new TicketChange(2, "Private", "staff only"))).EnsureSuccessStatusCode();
        NextKey(client);
        (await client.PostAsJsonAsync(url + "/entries", new TicketChange(3, "Connected", "confirmed"))).EnsureSuccessStatusCode();
        var updated = await client.GetFromJsonAsync<Ticket>(url);
        Assert.Equal("Triaged", updated!.State);
        Assert.NotNull(updated.Responded);
        Assert.Equal("Private", Assert.Single((await client.GetFromJsonAsync<Entry[]>(url + "/entries?before=4"))!, e => e.Body == "staff only").Kind);
        NextKey(client);
        (await client.PostAsJsonAsync(url + "/transitions", new TicketChange(4, "Cancel", "withdrawn"))).EnsureSuccessStatusCode();
        NextKey(client);
        (await client.PostAsJsonAsync(archive, new ArchiveRequest(1))).EnsureSuccessStatusCode();
    }
}
