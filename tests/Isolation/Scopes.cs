using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tenancy;

public class Scopes
{
    private const string Issuer = "https://example.invalid";
    private static readonly Guid A = Guid.Parse("7fc56270-e7a7-0fa8-1a59-35b72eacbe29");
    private static readonly Guid B = Guid.Parse("9d5ed678-fe57-bcca-6101-40957afab571");
    [Fact]
    public async Task TenantKeysAndForeignKeysRemainScopedAfterMigrations()
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
        await connection.OpenAsync();
        await using var check = new NpgsqlCommand("""
            WITH scoped AS (
                SELECT c.oid,c.relname,a.attnum AS tenant,c.relrowsecurity AND c.relforcerowsecurity AS secured
                FROM pg_class c JOIN pg_attribute a ON a.attrelid=c.oid
                WHERE c.relnamespace='public'::regnamespace AND c.relkind IN ('r','p')
                    AND a.attname='tenant_id' AND NOT a.attisdropped
            )
            SELECT s.relname, s.secured,
                   EXISTS(SELECT FROM pg_constraint k WHERE k.conrelid=s.oid AND k.contype='p'
                          AND k.conkey[1]=s.tenant AND NOT EXISTS(
                              SELECT FROM pg_attribute a WHERE a.attrelid=s.oid AND a.attname='id'
                              AND NOT a.attnum=ANY(k.conkey))) AS scoped_key,
                   NOT EXISTS(SELECT FROM pg_constraint k JOIN scoped parent ON parent.oid=k.confrelid
                              WHERE k.contype='f' AND k.conrelid=s.oid AND
                                (k.conkey[1]<>s.tenant OR k.confkey[1]<>parent.tenant OR NOT k.convalidated)) AS scoped_refs
            FROM scoped s
            """, connection);
        await using var reader = await check.ExecuteReaderAsync();
        var tables = new HashSet<string>();
        while (await reader.ReadAsync())
        {
            var table = reader.GetString(0);
            tables.Add(table);
            Assert.True(reader.GetBoolean(1), $"Missing forced row security on {table}");
            Assert.True(reader.GetBoolean(2), $"Missing tenant primary key on {table}");
            Assert.True(reader.GetBoolean(3), $"Unscoped foreign key on {table}");
        }
        foreach (var expected in new[] { "memberships", "customers", "tickets", "visits", "inbox", "evidence", "deliveries" })
            Assert.Contains(expected, tables);
    }


    [Fact]
    public async Task MembershipLookupAndReusedConnectionFailClosed()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"))
        { MaxPoolSize = 1 };
        await using var pool = NpgsqlDataSource.Create(settings.ConnectionString);
        await using var db = new TenancyDb(new DbContextOptionsBuilder<TenancyDb>().UseNpgsql(pool).Options);
        await db.Database.OpenConnectionAsync();
        var pid = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        Assert.Equal("sg_runtime", await db.Database.SqlQueryRaw<string>(
            "SELECT current_user::text AS \"Value\" FROM pg_roles WHERE rolname=current_user AND NOT rolsuper AND NOT rolbypassrls").SingleAsync());
        Assert.Equal(2, (await db.ReadAsync(Issuer, "shared", null, default)).Length);
        Assert.Equal(Role.Manager, Assert.Single(await db.ReadAsync(Issuer, "shared", A, default)).Role);
        Assert.Empty(await db.Set<Membership>().IgnoreQueryFilters().ToListAsync());
        await db.Database.CloseConnectionAsync();
        await db.Database.OpenConnectionAsync();
        Assert.Equal(pid, ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID);
        Assert.Empty(await db.Set<Company>().IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.Set<Identity>().IgnoreQueryFilters().ToListAsync());
        Assert.Equal(Role.Technician, Assert.Single(await db.ReadAsync(Issuer, "shared", B, default)).Role);
        Assert.Equal(A, Assert.Single(await db.ReadAsync(Issuer, "solo", null, default)).TenantId);
        Assert.Empty(await db.ReadAsync(Issuer, "solo", B, default));
        Assert.Empty(await db.ReadAsync("https://other.invalid", "shared", null, default));
        var denied = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE memberships SET active=true"));
        Assert.Equal("42501", denied.SqlState);
    }

    [Fact]
    public async Task DuplicateReferencesDoNotLeakAcrossCompanies()
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
        await connection.OpenAsync();
        foreach (var tenant in new[] { A, B })
        {
            await using var transaction = await connection.BeginTransactionAsync();
            await using var scope = new NpgsqlCommand("""
                SELECT set_config('app.issuer','https://example.invalid',true),
                       set_config('app.subject','shared',true),
                       set_config('app.tenant_id',$1,true)
                """, connection, transaction);
            scope.Parameters.AddWithValue(tenant.ToString());
            await scope.ExecuteNonQueryAsync();
            await using var tickets = new NpgsqlCommand("""
                SELECT tenant_id FROM ticket_samples WHERE number='SG-1042'
                """, connection, transaction);
            await using var reader = await tickets.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(tenant, reader.GetGuid(0));
            Assert.False(await reader.ReadAsync());
        }
    }
}
