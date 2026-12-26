using Npgsql;

namespace Worker;

public sealed class ProbeWorker(NpgsqlDataSource database, ILogger<ProbeWorker> logger) : BackgroundService
{
    // Claim and record the probe in one statement. A failed insert rolls back the claim.
    private const string Process = """
        WITH claimed AS (
            UPDATE system_outbox SET processed_at = now()
            WHERE id = (
                SELECT id FROM system_outbox
                WHERE processed_at IS NULL AND kind = 'probe'
                ORDER BY created_at, id LIMIT 1 FOR UPDATE SKIP LOCKED
            )
            RETURNING id
        )
        INSERT INTO probe_receipts(event_id) SELECT id FROM claimed RETURNING event_id
        """;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await using var command = database.CreateCommand(Process);
            if (await command.ExecuteScalarAsync(stoppingToken) is Guid id)
                logger.LogInformation("Processed probe {EventId}", id);
            else
                await Task.Delay(500, stoppingToken);
        }
    }
}
