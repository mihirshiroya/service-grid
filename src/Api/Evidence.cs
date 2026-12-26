using Microsoft.AspNetCore.DataProtection;
using System.Buffers.Binary;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;

public record Evidence(Guid TenantId, Guid Id, Guid? VisitId, string Media, Guid? TicketId = null, Guid? GrantId = null);
public record UploadGrant(Guid TenantId, Guid Id, Guid TicketId, Guid Actor, DateTimeOffset Expires, bool Used);
public record DownloadGrant(string Token, DateTimeOffset Expires);
public record Photo(string Media, byte[] Data);

public static partial class Desk
{
    private static async Task<IResult> GrantPhoto(Guid id, DeskDb db, CancellationToken ct)
    {
        if (!await db.Tickets.AnyAsync(t => t.Id == id, ct)) return Results.NotFound();
        var grant = new UploadGrant(db.Tenant!.Value, Guid.NewGuid(), id, db.Actor, DateTimeOffset.UtcNow.AddMinutes(10), false);
        db.Add(grant);
        return Results.Ok(new Receipt(grant.Id));
    }

    private static async Task<IResult> AttachPhoto(Guid id, Guid grant, Photo photo, DeskDb db, HttpContext context, CancellationToken ct)
    {
        var row = await db.Set<UploadGrant>().SingleOrDefaultAsync(g => g.Id == grant && g.Actor == db.Actor && g.TicketId == id, ct);
        if (row == null) return Results.NotFound();
        if (row.Used || row.Expires <= DateTimeOffset.UtcNow) return Results.Conflict();
        if (!EvidenceStore.Valid(photo)) return Results.BadRequest();
        var result = await EvidenceStore.Save(context, db, null, [photo], ct, row);
        if (result != 200) return Results.Problem(statusCode: result, title: "Photo scan failed.");
        await db.SaveChangesAsync(ct);
        db.Entry(row).CurrentValues.SetValues(row with { Used = true });
        var ticket = await db.Tickets.SingleAsync(t => t.Id == id, ct);
        var updated = ticket with { Version = ticket.Version + 1 };
        db.Entry(ticket).CurrentValues.SetValues(updated);
        return Record(db, updated, "Photo", "Ticket photo added");
    }

    private static ITimeLimitedDataProtector DownloadScope(IDataProtectionProvider keys, DeskDb db) =>
        keys.CreateProtector("ServiceGrid.Download.v1", db.Tenant!.Value.ToString("N"), db.Actor.ToString("N"))
            .ToTimeLimitedDataProtector();

    private static void MapEvidence(RouteGroupBuilder api)
    {
        api.MapPost("/tickets/{id:guid}/grants", GrantPhoto).WithName("GrantPhoto").Produces<Receipt>();
        api.MapPost("/tickets/{id:guid}/grants/{grant:guid}", AttachPhoto).WithName("AttachPhoto").Produces<Receipt>();
        api.MapGet("/tickets/{id:guid}/evidence", async (Guid id, DeskDb db, CancellationToken ct) =>
            await db.Set<Evidence>().Where(item => item.TicketId == id || db.Set<Scheduling.Visit>().Any(v => v.TicketId == id && v.Id == item.VisitId))
                .OrderBy(item => item.Id).Select(item => item.Id).ToArrayAsync(ct))
            .WithName("ListEvidence").Produces<Guid[]>();
        api.MapGet("/evidence/{id:guid}/grant", async (Guid id, DeskDb db, IDataProtectionProvider keys, CancellationToken ct) =>
        {
            if (!await db.Set<Evidence>().AnyAsync(e => e.Id == id, ct)) return Results.NotFound();
            var expires = DateTimeOffset.UtcNow.AddMinutes(2);
            var token = DownloadScope(keys, db).Protect(id.ToString("N"), expires);
            return Results.Ok(new DownloadGrant(token, expires));
        }).WithName("RequestEvidenceDownload").Produces<DownloadGrant>();
        api.MapGet("/evidence/{id:guid}", async (Guid id, [Microsoft.AspNetCore.Mvc.FromHeader(Name = "X-Evidence-Grant")] string? token,
            DeskDb db, IDataProtectionProvider keys, HttpContext context, CancellationToken ct) =>
        {
            var item = await db.Set<Evidence>().SingleOrDefaultAsync(e => e.Id == id, ct);
            if (item == null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(token) || token.Length > 2048) return Results.Forbid();
            try
            {
                if (DownloadScope(keys, db).Unprotect(token) != id.ToString("N")) return Results.Forbid();
            }
            catch (System.Security.Cryptography.CryptographicException) { return Results.Forbid(); }
            var path = EvidenceStore.PathFor(context, item);
            if (path == null || !File.Exists(path)) return Results.NotFound();
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(path, item.Media, item.Id + (item.Media == "image/png" ? ".png" : ".jpg"));
        }).WithName("DownloadEvidence").Produces<byte[]>(200, "application/octet-stream");
    }
}

public static class EvidenceStore
{
    public static string? PathFor(HttpContext context, Evidence item)
    {
        var root = context.RequestServices.GetRequiredService<IConfiguration>()["Evidence:Root"];
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) return null;
        var web = context.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootPath;
        if (web != null && Path.GetFullPath(root).StartsWith(Path.GetFullPath(web), StringComparison.OrdinalIgnoreCase)) return null;
        return Path.Combine(root, item.TenantId.ToString("N"), item.Id.ToString("N") + ".sg-photo");
    }

    public static bool Valid(Photo? p) => p?.Data is { Length: > 12 and <= 3145728 } && p.Media switch
    {
        "image/png" => p.Data.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
                     p.Data.AsSpan().EndsWith(new byte[] { 73, 69, 78, 68, 174, 66, 96, 130 }),
        "image/jpeg" => p.Data.AsSpan().StartsWith(new byte[] { 255, 216, 255 }) && p.Data.AsSpan().EndsWith(new byte[] { 255, 217 }),
        _ => false
    };

    // ClamAV INSTREAM over a local socket. Only an explicit clean reply permits storage.
    public static async Task<bool> Clean(string socket, byte[] bytes, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await client.ConnectAsync(new UnixDomainSocketEndPoint(socket), token);
        await using var stream = new NetworkStream(client);
        await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), token);
        var length = new byte[4];
        for (int i = 0; i < bytes.Length; i += 65536)
        {
            var block = bytes.AsMemory(i, Math.Min(65536, bytes.Length - i));
            BinaryPrimitives.WriteInt32BigEndian(length, block.Length);
            await stream.WriteAsync(length, token);
            await stream.WriteAsync(block, token);
        }
        await stream.WriteAsync(new byte[4], token);
        byte[] response = new byte[11];
        await stream.ReadExactlyAsync(response, token);
        return response.AsSpan().SequenceEqual("stream: OK\0"u8);
    }

    public static async Task<int> Save(HttpContext context, DeskDb db, Guid? visit, Photo[] photos, CancellationToken ct, UploadGrant? grant = null)
    {
        var socket = context.RequestServices.GetRequiredService<IConfiguration>()["Evidence:Socket"];
        if (string.IsNullOrWhiteSpace(socket)) return 503;
        try
        {
            foreach (var photo in photos)
            {
                var item = new Evidence(db.Tenant!.Value, Guid.NewGuid(), visit, photo.Media, grant?.TicketId, grant?.Id);
                var path = PathFor(context, item);
                if (path == null) return 503;
                if (!await Clean(socket, photo.Data, ct)) return 422;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                db.PendingFiles.Add(path);
                await file.WriteAsync(photo.Data, ct);
                db.Add(item);
            }
            return 200;
        }
        catch (Exception e) when (e is IOException or SocketException or UnauthorizedAccessException or OperationCanceledException) { return 503; }
    }
}
