using System.Text.Json;
using Inventory;
using Microsoft.EntityFrameworkCore;

public record Allocation(Guid Item, string Sku, string Warehouse, long Quantity);
public record StockBook(Stock[] Items, Movement[] Ledger);
public static partial class Desk
{
    private static void MapStock(RouteGroupBuilder api)
    {
        api.MapGet("/me/visits/{id:guid}/parts", async (Guid id, DeskDb db, IConfiguration config, CancellationToken ct) =>
        {
            if (!config.GetValue<bool>($"Inventory:{db.Tenant}:Enabled") || !config.GetValue<bool>($"Inventory:{db.Tenant}:CountVerified")) return Array.Empty<Allocation>();
            return await db.Database.SqlQuery<Allocation>($"""SELECT item AS "Item",sku AS "Sku",warehouse AS "Warehouse",quantity AS "Quantity" FROM assigned_parts({id})""").ToArrayAsync(ct);
        }).WithName("AssignedParts").WithMetadata(new PersonalAttendance()).Produces<Allocation[]>();
        api.MapGet("/stock", async (DeskDb db, IConfiguration config, CancellationToken ct) =>
        {
            if (!config.GetValue<bool>($"Inventory:{db.Tenant}:Enabled")) return Results.NotFound();
            return Results.Ok(new StockBook(await db.Set<Stock>().OrderBy(s => s.Sku).ToArrayAsync(ct),
     await db.Set<Movement>().OrderByDescending(s => s.Recorded).ToArrayAsync(ct)));
        }).WithName("StockBook").Produces<StockBook>();
        api.MapPost("/stock", (StockCommand input, DeskDb db, IConfiguration config, CancellationToken ct) => PostStock(input, null, db, config, ct)).WithName("PostStock").Produces<Receipt>();
        api.MapPost("/visits/{id:guid}/consumptions", (Guid id, StockCommand input, DeskDb db, IConfiguration config, CancellationToken ct) => PostStock(input, id, db, config, ct))
        .WithMetadata(new PersonalAttendance()).WithName("ConsumeStock").Produces<Receipt>();
    }
    private static async Task<IResult> PostStock(StockCommand input, Guid? visit, DeskDb db, IConfiguration config, CancellationToken ct)
    {
        if (!config.GetValue<bool>($"Inventory:{db.Tenant}:Enabled") || visit.HasValue && !config.GetValue<bool>($"Inventory:{db.Tenant}:CountVerified")) return Results.Forbid();
        if (!input.Valid() || visit.HasValue != (input.Kind == "Consume")) return Results.BadRequest();
        var id = Guid.NewGuid();
        var json = JsonSerializer.Serialize(input);
        var code = await db.Database.SqlQuery<int>($"""SELECT stock_command({id},{json}::jsonb,{visit}::uuid) AS "Value" """).SingleAsync(ct);
        return code == 200 ? Results.Ok(new Receipt(id)) : Results.Problem(statusCode: code, title: "Check quantity, hold, reference and available units.");
    }
}
