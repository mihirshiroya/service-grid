using System.Net;
using Worker;

public class AzureMailTests
{
    private sealed class FakeAzure : HttpMessageHandler
    {
        public List<Guid> Operations { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Post)
            {
                Operations.Add(Guid.Parse(request.Headers.GetValues("Operation-Id").Single()));
                if (Operations.Count == 1) throw new HttpRequestException("Response lost");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Conflict));
            }
            Assert.EndsWith("/" + Operations[0], request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"status":"Succeeded"}""") });
        }
    }
    [Fact]
    public async Task LostResponseAndRestartReuseProviderOperation()
    {
        using var server = new FakeAzure();
        using var http = new HttpClient(server);
        AzureMail NewWorker() => new(http, "fixture.communication.azure.com", "test@example.invalid", new byte[32]);
        var mail = new Envelope(Guid.NewGuid(), "to@example.invalid", "Visit booked", "Window", false);
        Assert.Equal("Submitted", await NewWorker().Submit(mail, default));
        Assert.Equal("Submitted", await NewWorker().Submit(mail, default));
        Assert.Equal("Accepted", await NewWorker().Submit(mail with { Poll = true }, default));
        Assert.Equal([mail.Operation], server.Operations.Distinct());
    }
    private sealed class PollServer(string payload) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Content);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) });
        }
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"status":42}""")]
    [InlineData("truncated")]
    public async Task InvalidPollResponseNeverTriggersResubmission(string payload)
    {
        using var http = new HttpClient(new PollServer(payload));
        var worker = new AzureMail(http, "fixture.communication.azure.com", "test@example.invalid", new byte[32]);
        Assert.Equal("Submitted", await worker.Submit(new Envelope(Guid.NewGuid(), "", "", "", true), default));
    }
}
