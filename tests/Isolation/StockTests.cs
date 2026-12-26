using Npgsql;
using System.Net;
using System.Net.Http.Json;
using Inventory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
public partial class SessionsTest
{
    private void EnableStock(Guid tenant)
    {
        var config = factory.Services.GetRequiredService<IConfiguration>();
        config[$"Inventory:{tenant}:Enabled"] = "true";
        config[$"Inventory:{tenant}:CountVerified"] = "true";
    }
    private static async Task<Guid> StockPost(HttpClient desk, StockCommand input, HttpStatusCode expected = HttpStatusCode.OK)
    {
        NextKey(desk);
        var response = await desk.PostAsJsonAsync("/api/v1/stock", input);
        Assert.Equal(expected, response.StatusCode);
        return expected == HttpStatusCode.OK ? (await response.Content.ReadFromJsonAsync<Receipt>())!.Id : Guid.Empty;
    }
    private static StockCommand Valve(string warehouse) => new("Create", Sku: "V", Warehouse: warehouse, Unit: "ea", Price: 10m, TaxClass: "Test", Threshold: 1);
    [Fact]
    public async Task PairedTransfersAndContention()
    {
        var company = await Create("store");
        using var desk = Client(true, "store", company); using var peer = Client(true, "store", company);
        await Prepare(desk); await Prepare(peer);
        const string path = "/api/v1/stock";
        await StockPost(desk, Valve("A"), HttpStatusCode.Forbidden);
        EnableStock(company);
        var a = await StockPost(desk, Valve("A")); var b = await StockPost(desk, Valve("B"));
        await StockPost(desk, new("Receive", a, 0, "ref"), HttpStatusCode.BadRequest);
        await StockPost(desk, new("Receive", a, 1, "ref"));
        await StockPost(desk, new("Receive", a, 1, "ref"), HttpStatusCode.Conflict);
        var send = new StockCommand("Transfer", a, 1, "move", Target: b);
        NextKey(desk); NextKey(peer);
        var results = await Task.WhenAll(desk.PostAsJsonAsync(path, send), peer.PostAsJsonAsync(path, send));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        await using var conn = new NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid")); await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(); await using var check = new NpgsqlCommand("SELECT set_config('app.tenant_id',$1,true)", conn, tx); check.Parameters.AddWithValue(company.ToString()); await check.ExecuteNonQueryAsync(); check.Parameters.Clear(); check.CommandText = "SELECT reconcile_stock()"; Assert.Equal(0, await check.ExecuteScalarAsync()); await tx.CommitAsync();
        var book = (await desk.GetFromJsonAsync<StockBook>(path))!;
        Assert.Equal(3, book.Ledger.Length); Assert.Equal(1, book.Items.Single(i => i.Id == b).Available);
        var second = await Create("other-store"); EnableStock(second);
        using var outside = Client(true, "other-store", second); await Prepare(outside);
        Assert.Empty((await outside.GetFromJsonAsync<StockBook>(path))!.Items);
        await StockPost(outside, send, HttpStatusCode.NotFound);
    }
}
