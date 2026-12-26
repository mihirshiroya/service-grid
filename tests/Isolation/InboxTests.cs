using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

public partial class SessionsTest
{
    private async Task CheckStream(HttpClient tech, Guid tenant, long cursor, long expected, Func<Task>? revoke = null)
    {
        var client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = req => req.Headers.Cookie = string.Join("; ", tech.DefaultRequestHeaders.GetValues("Cookie"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct = timeout.Token;
        using var socket = await client.ConnectAsync(new Uri("wss://localhost/hubs/inbox"), ct);
        async Task Send(object message) => await socket.SendAsync(
            new ArraySegment<byte>(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message) + "\u001e")),
            WebSocketMessageType.Text, true, ct);
        async Task<JsonElement> Receive()
        {
            var message = new byte[8192];
            var size = 0;
            while (true)
            {
                var packet = await socket.ReceiveAsync(message.AsMemory(size), ct);
                size += packet.Count;
                if (packet.EndOfMessage) break;
            }
            return JsonSerializer.Deserialize<JsonElement>(Encoding.UTF8.GetString(message, 0, size).Split('\u001e')[0]);
        }
        await Send(new { protocol = "json", version = 1 });
        Assert.Equal("{}", (await Receive()).ToString());
        await Send(new { type = 4, invocationId = "1", target = "Watch", arguments = new object[] { tenant, cursor } });
        var response = await Receive();
        Assert.Equal(expected, response.GetProperty("item").GetProperty("position").GetInt64());
        if (revoke != null)
        {
            await revoke();
            try
            {
                // SignalR can send completion, ping and close frames before the transport shuts down.
                var buffer = new byte[8192];
                while (true)
                {
                    var next = await socket.ReceiveAsync(buffer.AsMemory(), ct);
                    if (next.MessageType == WebSocketMessageType.Close) break;
                    Assert.True(next.EndOfMessage);
                    foreach (var frame in Encoding.UTF8.GetString(buffer, 0, next.Count).Split('\u001e', StringSplitOptions.RemoveEmptyEntries))
                    {
                        using var json = JsonDocument.Parse(frame);
                        Assert.Contains(json.RootElement.GetProperty("type").GetInt32(), new[] { 3, 6, 7 });
                    }
                }
            }
            catch (WebSocketException) when (!ct.IsCancellationRequested) { }
        }
        socket.Abort();
    }
}
