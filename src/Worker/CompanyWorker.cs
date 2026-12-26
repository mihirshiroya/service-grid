using Npgsql;

namespace Worker;

public sealed class CompanyWorker(NpgsqlDataSource database, IConfiguration config, ILogger<CompanyWorker> logger) : BackgroundService
{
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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tenants = config.GetSection("Worker:Tenants").Get<Guid[]>() ?? [];
        while (!stoppingToken.IsCancellationRequested)
        {
            var active = false;
            foreach (var tenant in tenants)
            {
                try { active |= await Pump(tenant, stoppingToken); }
                catch (NpgsqlException) { logger.LogWarning("Outbox connection interrupted. Unfinished claims expire automatically."); }
            }
            if (!active) await Task.Delay(1000, stoppingToken);
        }
    }
}
