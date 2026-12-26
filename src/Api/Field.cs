using Microsoft.EntityFrameworkCore;

public record Work(long Version, string Status, string Summary = "", int Minutes = 0,
    string Parts = "", bool Signed = false, string Reason = "", DateTimeOffset? Review = null);

public static partial class Desk
{
    private static async Task<IResult> FieldChange(Guid id, Work input, DeskDb db, CancellationToken ct)
    {
        if (input.Status is not ("En route" or "On site" or "Completed" or "Follow-up needed" or "No access")
            || input.Summary is null or { Length: > 4000 } || input.Parts is null or { Length: > 2000 }
            || input.Reason is null or { Length: > 1000 } || input.Minutes < 0)
            return Results.BadRequest();
        var result = await db.Database.SqlQuery<int>($"""
            SELECT field_change({id},{input.Version},{input.Status},{input.Summary.Trim()},
                {input.Minutes},{input.Parts.Trim()},{input.Signed},{input.Reason.Trim()},
                {(input.Review.HasValue ? input.Review.Value.ToUniversalTime() : (DateTimeOffset?)null)}::timestamptz) AS "Value"
            """).SingleAsync(ct);
        return result == 200 ? Results.Ok(new Receipt(id)) :
            Results.Problem(statusCode: result, title: $"Visit update rejected ({result})");
    }
}
