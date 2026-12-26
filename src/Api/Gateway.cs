using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;

public record GatewayNotice(string Kind, string Entity, long AmountPaise, DateTimeOffset Recorded);
public static partial class Desk
{
    // Provider assertions are evidence for reconciliation. They cannot authorize a ledger posting.
    public static void MapGateway(this WebApplication app)
    {
        app.MapPost("/hooks/razorpay/{account}", ReceivePayment).AllowAnonymous().ExcludeFromDescription();
    }
    private static async Task<IResult> ReceivePayment(string account, HttpRequest request, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        if (account.Length > 100 || account.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')) return Results.BadRequest();
        var settings = config.GetSection("Razorpay:" + account);
        if (settings["Secret"] is not { Length: >= 32 } secret || !Guid.TryParse(settings["Company"], out var company)) return Results.NotFound();
        var key = request.Headers["X-Razorpay-Event-Id"].ToString();
        var signature = request.Headers["X-Razorpay-Signature"].ToString();
        if (key.Length is < 1 or > 128 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-')) return Results.BadRequest();
        if (signature.Length != 64 || !signature.All(Uri.IsHexDigit)) return Results.Unauthorized();
        const int limit = 262144;
        var buffer = new byte[limit + 1];
        var count = await request.Body.ReadAtLeastAsync(buffer.AsMemory(), limit + 1, false, ct);
        if (count > limit) return Results.StatusCode(413);
        var raw = buffer.AsMemory(0, count);
        var computed = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), raw.Span);
        if (!CryptographicOperations.FixedTimeEquals(computed, Convert.FromHexString(signature))) return Results.Unauthorized();
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.GetProperty("account_id").GetString() != account) return Results.Unauthorized();
            var kind = root.GetProperty("event").GetString();
            if (kind is not ("payment.captured" or "refund.processed" or "refund.failed")) return Results.NoContent();
            var item = root.GetProperty("payload").GetProperty(kind == "payment.captured" ? "payment" : "refund").GetProperty("entity");
            if (item.GetProperty("currency").GetString() != "INR" || !item.GetProperty("amount").TryGetInt64(out var amount) || amount <= 0 ||
            item.GetProperty("id").GetString() is not { Length: > 0 and <= 128 } entity) return Results.BadRequest();
            var digest = SHA256.HashData(raw.Span);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id',{company.ToString()},true)", ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO gateway_events(tenant_id,account,event_key,kind,entity,amount_paise,digest)
            VALUES({company},{account},{key},{kind},{entity},{amount},{digest}) ON CONFLICT DO NOTHING
            """, ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return Results.BadRequest(); }
    }
    private static Task<GatewayNotice[]> GatewayHistory(DeskDb db, CancellationToken ct) => db.Database.SqlQuery<GatewayNotice>($"""
    SELECT kind AS "Kind",entity AS "Entity",amount_paise AS "AmountPaise",recorded AS "Recorded"
    FROM gateway_events WHERE tenant_id={db.Tenant} ORDER BY recorded DESC LIMIT 100
    """).ToArrayAsync(ct);
}
