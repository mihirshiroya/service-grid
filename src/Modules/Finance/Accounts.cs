namespace Finance;

public record TaxRule(DateOnly Start, DateOnly End, string Code, decimal Rate, string Approval)
{
    public bool Valid(DateOnly date, string code) => Start <= date && date <= End && Code == code && !string.IsNullOrWhiteSpace(Approval) && Rate >= 0 && Rate <= 100;
    public Taxes? Calculate(decimal taxable, string supply)
    {
        if (taxable <= 0 || taxable > 9999999999999m || !Money.Exact(taxable) || supply is not ("Local" or "Interstate")) return null;
        var gst = taxable * Rate / 100m;
        var part = supply == "Local" ? gst / 2 : gst;
        if (!Money.Exact(part)) return null;
        return supply == "Local" ? new(part, part, 0) : new(0, 0, part);
    }
}
public record Taxes(decimal Central, decimal State, decimal Integrated);
public record Source(Guid Job, string Ref, string SourceJson, string Zone);
public record Draft(Guid TicketId, string Series, string Year, string Supply, string Code, decimal Taxable, DateOnly Due, string Reason, string SupplierGstin, string RecipientGstin, string Place);
public record Snapshot(Source Job, Draft Input, TaxRule Rule);
public record Bill(Guid TenantId, Guid Id, Guid TicketId, Guid Actor, Guid? DraftId, string Series, string FinancialYear, long? Number,
 string Snapshot, decimal Taxable, decimal Central, decimal StateTax, decimal Integrated, string Currency, DateTimeOffset Recorded, DateOnly Due)
{
    public decimal Total => Taxable + Central + StateTax + Integrated;
}
public record Settlement(Guid TenantId, Guid Id, Guid BillId, Guid Actor, Guid? Parent, string Kind, decimal Amount, decimal Taxable, string Reference, string Reason, DateTimeOffset Recorded);
public record Posting(Guid BillId, string Kind, decimal Amount, string Reference, string Reason, Guid? Parent = null);
public static class Money
{
    public static bool Exact(decimal value) => decimal.Round(value, 2) == value;
    public static decimal Net(IEnumerable<Settlement> entries) => entries.Sum(e => e.Kind switch { "Payment" => e.Amount, "Refund" => -e.Amount, _ => 0 });
    public static decimal Balance(Bill bill, IEnumerable<Settlement> entries) => bill.Total - Net(entries) - entries.Where(e => e.Kind == "Credit").Sum(e => e.Amount);
    public static decimal Free(Settlement payment, Settlement[] rows) => payment.Amount - rows.Where(r => r.Kind == "Reserve" && r.Parent == payment.Id && !rows.Any(o => o.Parent == r.Id && o.Kind == "Failed")).Sum(r => r.Amount);
}
