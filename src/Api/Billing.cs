using Finance;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

public record FinanceAccess;
public record Account(Bill Invoice, Settlement[] Entries, decimal Net, decimal Balance, string Status);
public record BillingView(Source[] Jobs, Account[] Accounts);
public static partial class Desk
{
    private static void MapFinance(RouteGroupBuilder api)
    {
        var group = api.MapGroup("").WithMetadata(new FinanceAccess());
        group.MapGet("/billing/gateway", GatewayHistory).WithName("GatewayHistory").Produces<GatewayNotice[]>();
        group.MapGet("/billing", Accounts).WithName("Billing").Produces<BillingView>();
        group.MapPost("/invoices", DraftBill).WithName("DraftBill").Produces<Receipt>();
        group.MapPost("/invoices/{id:guid}/issue", IssueBill).WithName("IssueBill").Produces<Receipt>();
        group.MapPost("/payments", PostMoney).WithName("PostMoney").Produces<Receipt>();
        group.MapPost("/payments/{id:guid}/refunds", (Guid id, Posting input, DeskDb db, CancellationToken ct) => PostMoney(input with { Parent = id, Kind = "Reserve" }, db, ct)).WithName("ReserveRefund").Produces<Receipt>();
    }
    private static IQueryable<Source> Sources(DeskDb db) => db.Database.SqlQueryRaw<Source>("""
 SELECT job AS "Job",ref AS "Ref",source AS "SourceJson",zone AS "Zone" FROM billing_queue()
 """);
    private static DateOnly Today(string zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
    private static async Task<BillingView> Accounts(DeskDb db, CancellationToken ct)
    {
        var jobs = await Sources(db).ToArrayAsync(ct);
        var bills = await db.Set<Bill>().OrderByDescending(b => b.Recorded).ToArrayAsync(ct);
        var rows = (await db.Set<Settlement>().ToArrayAsync(ct)).ToLookup(s => s.BillId);
        var accounts = bills.Where(b => b.Number != null || jobs.Any(j => j.Job == b.TicketId)).Select(b =>
        {
            var entries = rows[b.Id].ToArray(); var net = Money.Net(entries); var balance = Money.Balance(b, entries);
            var status = b.Number == null ? "Draft" : balance < 0 ? "Customer credit" : balance == 0 ? "Paid" : b.Due < Today(JsonSerializer.Deserialize<Snapshot>(b.Snapshot)!.Job.Zone) ? "Overdue" : net > 0 ? "Partial" : "Unpaid";
            return new Account(b, entries, net, balance, status);
        }).ToArray();
        return new(jobs, accounts);
    }
    private static TaxRule? Rule(IConfiguration config, DeskDb db, Source job, string code)
    {
        var rules = config.GetSection($"Finance:{db.Tenant}:Rules").Get<TaxRule[]>() ?? [];
        var matching = rules.Where(r => r.Valid(Today(job.Zone), code)).ToArray();
        return matching.Length == 1 ? matching[0] : null;
    }
    private static async Task<IResult> DraftBill(Draft input, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        var job = await Sources(db).SingleOrDefaultAsync(j => j.Job == input.TicketId, ct);
        if (job == null) return Results.NotFound();
        if (new[] { input.Series, input.Year, input.Reason, input.Place, input.SupplierGstin, input.Code }.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 500) || input.Due < Today(job.Zone)) return Results.BadRequest();
        var rule = Rule(config, db, job, input.Code);
        var tax = rule?.Calculate(input.Taxable, input.Supply);
        if (tax == null) return Results.Problem(statusCode: 409, title: "Approved tax treatment required.");
        var bill = new Bill(db.Tenant!.Value, Guid.NewGuid(), job.Job, db.Actor, null, input.Series.Trim(), input.Year.Trim(), null,
        JsonSerializer.Serialize(new Snapshot(job, input, rule!)), input.Taxable, tax.Central, tax.State, tax.Integrated, "INR", DateTimeOffset.UtcNow, input.Due);
        db.Add(bill); return Results.Ok(new Receipt(bill.Id));
    }
    private static async Task<IResult> IssueBill(Guid id, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        var draft = await db.Set<Bill>().SingleOrDefaultAsync(b => b.Id == id && b.Number == null, ct);
        if (draft == null) return Results.NotFound();
        var snap = JsonSerializer.Deserialize<Snapshot>(draft.Snapshot)!;
        var source = await Sources(db).SingleOrDefaultAsync(j => j.Job == draft.TicketId, ct);
        if (source != snap.Job || Rule(config, db, source, snap.Input.Code) != snap.Rule) return Results.Conflict();
        // Desk writes hold a tenant transaction lock. The unique index also protects the number.
        var last = await db.Set<Bill>().Where(b => b.FinancialYear == draft.FinancialYear && b.Series == draft.Series).MaxAsync(b => b.Number, ct);
        var issued = draft with { Id = Guid.NewGuid(), Number = (last ?? 0) + 1, DraftId = id, Recorded = DateTimeOffset.UtcNow, Actor = db.Actor };
        db.Add(issued); return Results.Ok(new Receipt(issued.Id));
    }
    private static async Task<IResult> PostMoney(Posting input, DeskDb db, CancellationToken ct)
    {
        if (input.Amount <= 0 || !Money.Exact(input.Amount) || input.Amount > 99999999999999m || string.IsNullOrWhiteSpace(input.Reference) || string.IsNullOrWhiteSpace(input.Reason)) return Results.BadRequest();
        var bill = await db.Set<Bill>().SingleOrDefaultAsync(b => b.Id == input.BillId && b.Number != null, ct);
        if (bill == null) return Results.NotFound();
        var rows = await db.Set<Settlement>().Where(s => s.BillId == bill.Id).ToArrayAsync(ct);
        var reference = input.Reference.Trim();
        if (await db.Set<Settlement>().AnyAsync(s => s.Kind == input.Kind && s.Reference == reference, ct)) return Results.Conflict();
        var parent = rows.SingleOrDefault(s => s.Id == input.Parent); decimal taxable = 0;
        switch (input.Kind)
        {
            case "Payment":
                if (input.Parent != null || input.Amount > Money.Balance(bill, rows)) return Results.Conflict();
                break;
            case "Credit":
                if (input.Parent != null || input.Amount + rows.Where(r => r.Kind == "Credit").Sum(r => r.Amount) > bill.Total) return Results.Conflict();
                taxable = input.Amount * bill.Taxable / bill.Total;
                if (!Money.Exact(taxable)) return Results.Conflict();
                break;
            case "Reserve":
                if (parent?.Kind != "Payment" || input.Amount > Money.Free(parent, rows)) return Results.Conflict();
                break;
            case "Refund":
            case "Failed":
                if (parent?.Kind != "Reserve" || input.Amount != parent.Amount || rows.Any(r => r.Parent == parent.Id)) return Results.Conflict();
                break;
            default: return Results.BadRequest();
        }
        var row = new Settlement(bill.TenantId, Guid.NewGuid(), bill.Id, db.Actor, input.Parent, input.Kind, input.Amount, taxable, reference, input.Reason, DateTimeOffset.UtcNow);
        db.Add(row); return Results.Ok(new Receipt(row.Id));
    }
}
