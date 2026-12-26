using System.Runtime.CompilerServices;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

public record Notice(long Position, string Message, DateTimeOffset CreatedAt);
public static partial class Desk
{
    internal static Task<Notice[]> ReadInbox(DeskDb db, long cursor, CancellationToken ct) =>
        db.Database.SqlQuery<Notice>($"""
            SELECT position AS "Position",message AS "Message",created_at AS "CreatedAt"
            FROM inbox WHERE position>{cursor} AND recipient={db.Actor}
            ORDER BY position LIMIT 50
            """).ToArrayAsync(ct);
}

public sealed class InboxHub(DeskDb db) : Hub
{
    public async IAsyncEnumerable<Notice> Watch(Guid company, long after, [EnumeratorCancellation] CancellationToken ct)
    {
        var user = Context.User!;
        if (!Guid.TryParse(user.FindFirstValue("company"), out var tenant) || tenant != company || after < 0)
        { Context.Abort(); yield break; }
        db.Tenant = tenant;
        while (!ct.IsCancellationRequested)
        {
            Notice[] batch;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    SELECT set_config('app.issuer',{user.FindFirstValue("iss")!},true),
                        set_config('app.subject',{user.FindFirstValue("sub")!},true),
                        set_config('app.tenant_id',{tenant.ToString()},true),set_config('app.lookup','off',true)
                    """, ct);
                db.Actor = await db.Database.SqlQueryRaw<Guid>("""SELECT id AS "Value" FROM memberships WHERE active AND role='Technician'""").SingleOrDefaultAsync(ct);
                if (db.Actor == Guid.Empty) { Context.Abort(); yield break; }
                batch = await Desk.ReadInbox(db, after, ct);
                await tx.CommitAsync(ct);
            }
            foreach (var item in batch) { after = item.Position; yield return item; }
            if (batch.Length < 50) await Task.Delay(3000, ct);
        }
    }
}
