using Npgsql;

internal static class TransportPolicy
{
    internal static void ValidateDatabase(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Missing ServiceGrid connection.");
        var options = new NpgsqlConnectionStringBuilder(connection);
        if (options.SslMode != SslMode.VerifyFull || options.IncludeErrorDetail || options.LogParameters)
            throw new InvalidOperationException("Require SSL Mode=VerifyFull with error details and parameter logging disabled.");
    }
}
