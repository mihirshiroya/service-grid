using Npgsql;

namespace Worker;

public sealed class CompanyWorker(NpgsqlDataSource database, IConfiguration config, ILogger<CompanyWorker> logger) : BackgroundService
{
    private async Task Sweep(Guid tenant, CancellationToken ct)
    {
        if (config.GetValue<bool>($"Inventory:{tenant}:Enabled"))
        {
            await using var conn = await database.OpenConnectionAsync(ct);
            await using var scope = await Scope(conn, tenant, ct);
            await using var reconcile = new NpgsqlCommand("SELECT reconcile_stock()", conn, scope);
            if (await reconcile.ExecuteScalarAsync(ct) is int count && count > 0) logger.LogError("Inventory discrepancy in {Count} bins", count);
            await scope.CommitAsync(ct);
        }
        var root = config["Evidence:Root"];
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) return;
        var directory = Path.Combine(root, tenant.ToString("N"));
        if (!Directory.Exists(directory)) return;
        foreach (var file in Directory.EnumerateFiles(directory, "*.sg-photo"))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id) ||
                File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-1)) continue;
            await using var connection = await database.OpenConnectionAsync(ct);
            await using var tx = await Scope(connection, tenant, ct);
            await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended($1,0))", connection, tx);
            cmd.Parameters.AddWithValue(tenant.ToString());
            await cmd.ExecuteNonQueryAsync(ct);
            cmd.Parameters.Clear();
            cmd.CommandText = "SELECT evidence_referenced($1)";
            cmd.Parameters.AddWithValue(id);
            if (await cmd.ExecuteScalarAsync(ct) is false) File.Delete(file);
            await tx.CommitAsync(ct);
        }
    }
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(8) };
    private async Task<bool> Send(Guid tenant, CancellationToken ct)
    {
        var settings = config.GetSection($"Mail:{tenant}");
        if (!settings.GetValue<bool>("Enabled")) return false;
        var provider = new AzureMail(Client, settings["Host"] ?? "", settings["Sender"] ?? "", Convert.FromBase64String(settings["Key"] ?? ""));
        await using var connection = await database.OpenConnectionAsync(ct);
        await using var tx = await Scope(connection, tenant, ct);
        await using var cmd = new NpgsqlCommand("SELECT * FROM next_mail()", connection, tx);
        Envelope? mail = null;
        await using (var row = await cmd.ExecuteReaderAsync(ct))
        {
            if (await row.ReadAsync()) mail = new Envelope(row.GetGuid(1), row.GetString(2), row.GetString(3), row.GetString(4), row.GetBoolean(5));
        }
        if (mail != null)
        {
            var outcome = await provider.Submit(mail, ct);
            cmd.CommandText = "SELECT finish_mail($1,$2)";
            cmd.Parameters.AddWithValue(mail.Operation);
            cmd.Parameters.AddWithValue(outcome);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return mail != null;
    }
    private async Task<NpgsqlTransaction> Scope(NpgsqlConnection connection, Guid tenant, CancellationToken ct)
    {
        var tx = await connection.BeginTransactionAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id',$1,true)", connection, tx);
        cmd.Parameters.AddWithValue(tenant.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
        return tx;
    }

    private async Task<bool> Pump(Guid tenant, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        Guid id, token;
        await using (var claim = await Scope(connection, tenant, ct))
        {
            await using var command = new NpgsqlCommand("SELECT * FROM claim_event()", connection, claim);
            await using (var row = await command.ExecuteReaderAsync(ct))
            {
                if (!await row.ReadAsync(ct)) return false;
                id = row.GetGuid(0);
                token = row.GetGuid(1);
            }
            await claim.CommitAsync(ct);
        }
        try
        {
            await using var work = await Scope(connection, tenant, ct);
            await using var command = new NpgsqlCommand("SELECT publish_event($1,$2)", connection, work);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(token);
            await command.ExecuteNonQueryAsync(ct);
            await work.CommitAsync(ct);
        }
        catch (PostgresException ex)
        {
            await using var failure = await Scope(connection, tenant, ct);
            await using var command = new NpgsqlCommand("SELECT fail_event($1,$2,$3)", connection, failure);
            command.Parameters.AddWithValue(id);
            command.Parameters.AddWithValue(token);
            command.Parameters.AddWithValue(ex.SqlState[..2] is "22" or "23");
            await command.ExecuteNonQueryAsync(ct);
            await failure.CommitAsync(ct);
            logger.LogWarning("Outbox processing failed for event {Id}, SQLSTATE {Code}", id, ex.SqlState);
        }
        return true;
    }

    private async Task MonitorCompany(Guid tenant, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        await using var tx = await Scope(connection, tenant, ct);
        await using var cmd = new NpgsqlCommand("SELECT check_deadlines()", connection, tx);
        await cmd.ExecuteNonQueryAsync(ct);
        cmd.CommandText = "SELECT issue FROM operational_alarms()";
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                logger.LogError(new EventId(5101, "CompanyAlarm"), "Company {Company} needs review for {Issue}", tenant, reader.GetString(0));
        }
        await tx.CommitAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tenants = config.GetSection("Worker:Tenants").Get<Guid[]>() ?? [];
        var nextAlert = DateTimeOffset.MinValue;
        var nextSweep = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var active = false;
            var scan = DateTimeOffset.UtcNow >= nextAlert; if (scan) nextAlert = DateTimeOffset.UtcNow.AddMinutes(1);
            var cleanup = DateTimeOffset.UtcNow >= nextSweep;
            if (cleanup) nextSweep = DateTimeOffset.UtcNow.AddHours(12);
            foreach (var tenant in tenants)
            {
                if (cleanup) try { await Sweep(tenant, stoppingToken); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or NpgsqlException) { logger.LogWarning("Evidence cleanup deferred."); }
                try
                {
                    if (scan) await MonitorCompany(tenant, stoppingToken);
                    active |= await Pump(tenant, stoppingToken);
                    active |= await Send(tenant, stoppingToken);
                }
                catch (Exception e) when (e is FormatException or InvalidOperationException) { logger.LogWarning("Check tenant delivery settings."); }
                catch (NpgsqlException) { logger.LogWarning("Outbox connection interrupted. Unfinished claims expire automatically."); }
            }
            if (!active) await Task.Delay(1000, stoppingToken);
        }
    }
}
