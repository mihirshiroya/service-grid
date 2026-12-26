using System.Net;
using System.Net.Http.Json;
using CRM;

public partial class SessionsTest
{
    [Fact]
    public async Task ImportReconcilesWithoutSharingSourceIds()
    {
        const string path = "/api/v1/imports/customers";
        const string csv = "source,name,contact,phone,email,preference,billing,site,address\nA,Lotus,Maya,9876543210,,Phone,,Main,\"Road, 2\"\n";
        foreach (var owner in new[] { "import-a", "import-b" })
        {
            using var client = Client(true, owner, await Create(owner));
            await Prepare(client);
            async Task<ImportReport> Preview(string data)
            {
                NextKey(client);
                var response = await client.PostAsJsonAsync(path + "/preview", new ImportRequest(data));
                return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ImportReport>())!;
            }
            var mixed = csv + "B,Example,Sue,+919876543210,,Phone,,Main,Address\ninvalid\n";
            var report = await Preview(mixed);
            Assert.Equal((3, 1, 1, 1), (report.Total, report.Ready, report.Duplicates, report.Invalid));
            NextKey(client);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path, new ImportRequest(mixed))).StatusCode);
            Assert.Empty((await client.GetFromJsonAsync<CustomerView[]>("/api/v1/customers"))!);
            Assert.Equal(1, (await Preview(csv)).Ready);
            NextKey(client);
            for (int i = 0; i < 2; i++) (await client.PostAsJsonAsync(path, new ImportRequest(csv))).EnsureSuccessStatusCode();
            var row = Assert.Single((await client.GetFromJsonAsync<CustomerView[]>("/api/v1/customers"))!);
            Assert.Equal("Road, 2", row.Sites[0].Address);
            Assert.Equal(row.Customer.Id, Assert.Single((await Preview(csv)).Rows).CustomerId);
        }
    }
}
