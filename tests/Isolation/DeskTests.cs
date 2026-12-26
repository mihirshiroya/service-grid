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
}
