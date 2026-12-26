using Microsoft.EntityFrameworkCore;
using Service;

public record FollowUp(Guid TicketId, string Reference, long Version, DateTimeOffset ReviewAt);
public record TransitionReceipt(Guid Id, long Version, string[] Actions);
public static partial class Desk
{
    private static void MapFollowUps(RouteGroupBuilder api)
    {
        api.MapGet("/me/followups", async (DeskDb db, CancellationToken ct) => await db.Database.SqlQueryRaw<FollowUp>("""
            SELECT ticket_id AS "TicketId",reference AS "Reference",version AS "Version",review_at AS "ReviewAt"
            FROM my_followups() ORDER BY review_at
            """).ToArrayAsync(ct)).WithMetadata(new PersonalAttendance()).WithName("FollowUps").Produces<FollowUp[]>();
        api.MapPost("/me/followups/{id:guid}/resume", async (Guid id, TicketChange input, DeskDb db, CancellationToken ct) =>
        {
            if (input.Action != "Resume" || string.IsNullOrWhiteSpace(input.Text) || input.Text.Length > 4000) return Results.BadRequest();
            var code = await db.Database.SqlQuery<int>($"""SELECT resume_followup({id},{input.Version},{input.Text}) AS "Value" """).SingleAsync(ct);
            return code == 200 ? Results.Ok(new Receipt(id)) : Results.Problem(statusCode: code, title: "Resume rejected.");
        }).WithMetadata(new PersonalAttendance()).WithName("ResumeFollowUp").Produces<Receipt>();
    }
}
