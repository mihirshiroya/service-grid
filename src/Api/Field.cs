using Microsoft.EntityFrameworkCore;

public record Work(long Version, string Status, string Summary = "", int Minutes = 0,
    string Parts = "", bool Signed = false, string Reason = "", DateTimeOffset? Review = null, Photo[]? Photos = null, DateTimeOffset? FinishedAt = null);

public static partial class Desk
{
    private static async Task<IResult> FieldChange(Guid id, Work input, HttpContext context, DeskDb db, CancellationToken ct)
    {
        if (input.Status is not ("En route" or "On site" or "Completed" or "Follow-up needed" or "No access")
            || input.Summary is null or { Length: > 4000 } || input.Parts is null or { Length: > 2000 }
            || input.Reason is null or { Length: > 1000 } || input.Minutes < 0)
            return Results.BadRequest();
        if (input.Photos is { Length: > 0 } files && (files.Length > 3 || files.Any(p => !EvidenceStore.Valid(p)) || input.Status is "En route" or "On site")) return Results.BadRequest();
        if (input.FinishedAt is { } stamp)
        {
            if (input.Status != "Completed" || stamp.Year is 1 or 9999) return Results.BadRequest();
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.finished_at',{stamp.UtcDateTime.ToString("O")},true)", ct);
        }
        int result;
        try
        {
            result = await db.Database.SqlQuery<int>($"""
            SELECT field_change({id},{input.Version},{input.Status},{input.Summary.Trim()},
                {input.Minutes},{input.Parts.Trim()},{input.Signed},{input.Reason.Trim()},
                {(input.Review.HasValue ? input.Review.Value.ToUniversalTime() : (DateTimeOffset?)null)}::timestamptz) AS "Value"
            """).SingleAsync(ct);
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == "22007") { return Results.Problem(statusCode: 400, title: "Finish time must fall between arrival and now."); }
        if (result == 200 && input.Photos is { Length: > 0 } photos) { result = await EvidenceStore.Save(context, db, id, photos, ct); }
        return result == 200 ? Results.Ok(new Receipt(id)) :
            Results.Problem(statusCode: result, title: $"Visit update rejected ({result})");
    }
}
