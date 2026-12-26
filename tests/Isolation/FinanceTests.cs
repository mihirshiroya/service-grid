using Finance;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
public partial class SessionsTest
{
    [Fact]
    public void TaxExamplesRequireExactPaise()
    {
        var rule = new TaxRule(new(2024, 1, 1), new(2030, 1, 1), "EXAMPLE", 18, "Synthetic");
        Assert.Equal(new Taxes(90, 90, 0), rule.Calculate(1000, "Local"));
        Assert.Equal(new Taxes(0, 0, 180), rule.Calculate(1000, "Interstate"));
        Assert.Null(rule.Calculate(.01m, "Local"));
        Assert.Null(rule.Calculate(1000, "Special"));
    }
    private async Task VerifyMoney(HttpClient desk, Guid tenant, Guid ticket)
    {
        var draft = new Draft(ticket, "TEST", "sample", "Local", "EXAMPLE", 1000, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)), "Labour and parts", "TEST", "", "Local");
        NextKey(desk);
        Assert.Equal(HttpStatusCode.Conflict, (await desk.PostAsJsonAsync("/api/v1/invoices", draft)).StatusCode);
        var settings = factory.Services.GetRequiredService<IConfiguration>().GetSection($"Finance:{tenant}:Rules:0");
        settings["Start"] = "2020-01-01"; settings["End"] = "2099-01-01"; settings["Code"] = "EXAMPLE"; settings["Approval"] = "Synthetic"; settings["Rate"] = "18";
        NextKey(desk);
        var saved = (await desk.PostAsJsonAsync("/api/v1/invoices", draft)).EnsureSuccessStatusCode();
        var id = (await saved.Content.ReadFromJsonAsync<Receipt>())!.Id;
        var path = "/api/v1/invoices/" + id + "/issue";
        using var peer = Client(true, "field-admin", tenant); await Prepare(peer); NextKey(desk);
        var results = await Task.WhenAll(desk.PostAsync(path, null), peer.PostAsync(path, null));
        var bill = (await Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<Receipt>())!.Id;
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        async Task<Guid> Post(string kind, decimal amount, string reference, Guid? parent = null)
        {
            NextKey(desk);
            var p = new Posting(bill, kind, amount, reference, "Synthetic", parent);
            var result = await desk.PostAsJsonAsync("/api/v1/payments", p);
            (await desk.PostAsJsonAsync("/api/v1/payments", p)).EnsureSuccessStatusCode();
            return (await result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Receipt>())!.Id;
        }
        var payment = await Post("Payment", 500, "A");
        var partialBill = Assert.Single((await desk.GetFromJsonAsync<BillingView>("/api/v1/billing"))!.Accounts);
        Assert.Equal(ticket, partialBill.Invoice.TicketId);
        Assert.Equal(2, partialBill.Invoice.Snapshot.Split("Labour minutes").Length - 1);
        Assert.Equal(680m, partialBill.Balance);
        Assert.Equal("Partial", partialBill.Status);
        Assert.Single((await desk.GetFromJsonAsync<Service.Ticket[]>("/api/v1/tickets?queue=history"))!);
        await Post("Payment", 680, "B");
        await Post("Credit", 118, "C"); var hold = await Post("Reserve", 118, "D", payment);
        NextKey(desk);
        Assert.Equal(HttpStatusCode.Conflict, (await desk.PostAsJsonAsync("/api/v1/payments", new Posting(bill, "Reserve", 400, "X", "excess", payment))).StatusCode);
        await Post("Refund", 118, "E", hold);
        NextKey(desk); NextKey(peer);
        var attempts = await Task.WhenAll(desk.PostAsJsonAsync("/api/v1/payments", new Posting(bill, "Reserve", 382, "race1", "request", payment)), peer.PostAsJsonAsync("/api/v1/payments", new Posting(bill, "Reserve", 382, "race2", "request", payment)));
        Assert.Single(attempts, x => x.StatusCode == HttpStatusCode.Conflict);
        var reserved = await Assert.Single(attempts, x => x.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<Receipt>();
        await Post("Failed", 382, "release", reserved!.Id);
        var account = Assert.Single((await desk.GetFromJsonAsync<BillingView>("/api/v1/billing"))!.Accounts);
        Assert.Equal(1062, account.Net); Assert.Equal(0, account.Balance);
        Assert.Contains("Labour minutes", account.Invoice.Snapshot);
        Assert.Equal(1, account.Invoice.Number);
        using var outside = Client(true, "report-other", await Create("report-other")); await Prepare(outside);
        using var technician = Client(true, "field-tech", tenant); await Prepare(technician);
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync("/api/v1/reports/cash?csv=true")).StatusCode);
        Assert.StartsWith("\"'", Reporting.Report.Cell("  =SUM(1)"));
        foreach (var metric in new[] { "cash", "net-billed", "completion", "sla", "visits", "first-visit" })
        {
            var url = "/api/v1/reports/" + metric; var report = (await desk.GetFromJsonAsync<Reporting.Report>(url))!;
            Assert.Empty((await outside.GetFromJsonAsync<Reporting.Report>(url))!.Rows);
            Assert.Single((await outside.GetStringAsync(url + "?csv=true")).Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
            if (metric == "first-visit") Assert.Equal(0m, report.Total);
            if (metric is "cash" or "net-billed") { Assert.Equal(metric == "cash" ? 1062m : 900m, report.Total); var csv = await desk.GetStringAsync(url + "?csv=true&cutoff=" + Uri.EscapeDataString(report.Cutoff.ToString("O"))); Assert.Equal(report.Csv(), csv); }
        }
    }
}
