namespace Inventory;

public record Stock(Guid TenantId, Guid Id, string Sku, string Warehouse, string Unit, decimal Price, string TaxClass,
 bool Active, int Threshold, int OnHand, int Reserved, bool Frozen, bool Low, long Version)
{
    public int Available => OnHand - Reserved;
}
public record Movement(Guid TenantId, Guid Id, Guid StockId, Guid Actor, string Kind, int Units, int Held, string Reason,
 Guid? TicketId, Guid? VisitId, Guid? Original, DateTimeOffset? ReviewAt, DateTimeOffset Recorded);
public record StockCommand(string Kind, Guid? StockId = null, int Quantity = 0, string Reason = "", Guid? TicketId = null,
 Guid? Target = null, DateTimeOffset? ReviewAt = null, string Sku = "", string Warehouse = "", string Unit = "", decimal Price = 0,
 string TaxClass = "", int Threshold = 0, long? Version = null)
{
    public bool Valid() => Reason is { Length: <= 500 } && (Kind == "Create" ?
    new[] { Sku, Warehouse, Unit, TaxClass }.All(s => !string.IsNullOrWhiteSpace(s) && s.Length <= 100 && s.Trim() == s)
    && Price >= 0 && Price == decimal.Round(Price, 2) && Threshold >= 0 :
    StockId.HasValue && (Kind is "Activate" or "Deactivate" || Quantity > 0 && !string.IsNullOrWhiteSpace(Reason)));
}
