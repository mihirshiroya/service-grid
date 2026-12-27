using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Worker;

public record Envelope(Guid Operation, string Address, string Subject, string Body, bool Poll);
public sealed class AzureMail(HttpClient http, string host, string sender, byte[] key)
{
    public async Task<string> Submit(Envelope mail, CancellationToken ct)
    {
        if (!host.EndsWith(".communication.azure.com", StringComparison.OrdinalIgnoreCase) ||
           Uri.CheckHostName(host) != UriHostNameType.Dns || key.Length == 0 || string.IsNullOrWhiteSpace(sender))
            throw new InvalidOperationException("Invalid ACS mail configuration.");
        var path = (mail.Poll ? "/emails/operations/" + mail.Operation : "/emails:send") + "?api-version=2023-03-31";
        var method = mail.Poll ? HttpMethod.Get : HttpMethod.Post;
        using var request = new HttpRequestMessage(method, "https://" + host + path);
        var data = mail.Poll ? Array.Empty<byte>() : JsonSerializer.SerializeToUtf8Bytes(new
        {
            senderAddress = sender,
            recipients = new { to = new[] { new { address = mail.Address } } },
            content = new { subject = mail.Subject, plainText = mail.Body }
        });
        if (!mail.Poll)
        {
            request.Content = new ByteArrayContent(data);
            request.Content.Headers.ContentType = new("application/json");
            request.Headers.Add("Operation-Id", mail.Operation.ToString());
        }
        var date = DateTime.UtcNow.ToString("R", CultureInfo.InvariantCulture);
        var hash = Convert.ToBase64String(SHA256.HashData(data));
        var signed = Encoding.UTF8.GetBytes($"{method.Method}\n{path}\n{date};{host};{hash}");
        var signature = Convert.ToBase64String(HMACSHA256.HashData(key, signed));
        request.Headers.Add("x-ms-date", date);
        request.Headers.Add("x-ms-content-sha256", hash);
        request.Headers.TryAddWithoutValidation("Authorization", "HMAC-SHA256 SignedHeaders=x-ms-date;host;x-ms-content-sha256&Signature=" + signature);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!mail.Poll) return (int)response.StatusCode switch
            {
                202 or 409 or 408 or >= 500 => "Submitted",
                429 => "Queued",
                _ => "Failed"
            };
            if (!response.IsSuccessStatusCode) return "Submitted";
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
                return "Submitted";
            return status.GetString() switch
            {
                "Succeeded" => "Accepted",
                "Failed" or "Canceled" => "Failed",
                _ => "Submitted"
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            // An ambiguous POST result must be polled under its original operation ID.
            return "Submitted";
        }
    }
}
