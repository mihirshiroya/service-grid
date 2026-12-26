using Microsoft.EntityFrameworkCore;

public record Delivery(Guid Id, string Recipient, string Action, string Status, int Attempts, long Version, DateTimeOffset CreatedAt, string Channel);
public record RetryDelivery(long Version);
public static partial class Desk
{
    private static void MapDelivery(RouteGroupBuilder api)
    {
        api.MapGet("/tickets/{id:guid}/deliveries", async (Guid id, DeskDb db, CancellationToken ct) =>
            await db.Database.SqlQuery<Delivery>($"""
                SELECT d.id AS "Id",recipient AS "Recipient",action AS "Action",d.status AS "Status",
                    attempts AS "Attempts",d.version AS "Version",created_at AS "CreatedAt",'Email' AS "Channel"
                FROM deliveries d JOIN visits v ON (v.tenant_id,v.id)=(d.tenant_id,d.visit_id)
                WHERE v.ticket_id={id} ORDER BY created_at DESC
                """).ToArrayAsync(ct)).WithName("DeliveryHistory").Produces<Delivery[]>();
        api.MapPost("/deliveries/{id:guid}/retry", async (Guid id, RetryDelivery input, DeskDb db, CancellationToken ct) =>
        {
            var code = await db.Database.SqlQuery<int>($"""SELECT retry_delivery({id},{input.Version}) AS "Value" """).SingleAsync(ct);
            return code == 200 ? Results.Ok(new Receipt(id)) : Results.Problem(statusCode: code, title: "Cannot retry delivery.");
        }).WithName("RetryDelivery").Produces<Receipt>();
    }
}
