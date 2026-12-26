using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
public partial class SessionsTest
{
    [Fact]
    public async Task SignedEventsAreScopedAndReplaySafe()
    {
        var tenant = await Create("payments-owner");
        var config = factory.Services.GetRequiredService<IConfiguration>();
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        config["Razorpay:acc_demo:Secret"] = secret;
        config["Razorpay:acc_demo:Company"] = tenant.ToString();
        using var client = Client();
        async Task<HttpStatusCode> Send(string kind, string id, bool tamper = false, string account = "acc_demo")
        {
            var type = kind.Split('.')[0];
            var json = System.Text.Json.JsonSerializer.Serialize(new { account_id = account, @event = kind, payload = new Dictionary<string, object> { { type, new { entity = new { id = "ref", currency = "INR", amount = 11800 } } } } });
            using var req = new HttpRequestMessage(HttpMethod.Post, "/hooks/razorpay/acc_demo");
            req.Headers.Add("X-Razorpay-Event-Id", id);
            req.Headers.Add("X-Razorpay-Signature", Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(json))));
            req.Content = new StringContent(json + (tamper ? " " : ""), Encoding.UTF8, "application/json");
            return (await client.SendAsync(req)).StatusCode;
        }
        Assert.Equal(HttpStatusCode.Unauthorized, await Send("payment.captured", "a", true));
        Assert.Equal(HttpStatusCode.Unauthorized, await Send("payment.captured", "a", account: "wrong"));
        Assert.Equal(HttpStatusCode.NoContent, await Send("refund.processed", "b"));
        var results = await Task.WhenAll(Send("payment.captured", "a"), Send("payment.captured", "a"));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.NoContent, r));
        const string path = "/api/v1/billing/gateway";
        using var owner = Client(true, "payments-owner", tenant);
        using var other = Client(true, "other-payments", await Create("other-payments"));
        Assert.Equal(2, (await owner.GetFromJsonAsync<GatewayNotice[]>(path))!.Length);
        Assert.Empty((await other.GetFromJsonAsync<GatewayNotice[]>(path))!);
        Assert.Empty((await owner.GetFromJsonAsync<BillingView>("/api/v1/billing"))!.Accounts);
    }
}
