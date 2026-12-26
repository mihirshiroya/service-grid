using Npgsql;

public class VisitConstraint
{
    [Theory]
    [InlineData(0, 60, true)]
    [InlineData(0, 59, false)]
    [InlineData(15, 60, false)]
    [InlineData(15, 75, true)]
    public async Task DatabaseEnforcesHalfOpenTravelRange(int buffer, int offset, bool allowed)
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__ServiceGrid"));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var seed = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id',md5('A')::uuid::text,true),
                set_config('app.issuer','https://example.invalid',true),set_config('app.subject','shared',true);
            INSERT INTO customers VALUES(md5('A')::uuid,md5('customer')::uuid,'Test','T','12345678','','Phone','');
            INSERT INTO sites VALUES(md5('A')::uuid,md5('site')::uuid,md5('customer')::uuid,'Site','Road');
            INSERT INTO tickets VALUES(md5('A')::uuid,md5('job')::uuid,md5('customer')::uuid,md5('site')::uuid,
                'Road','SG-TEST','Phone','AC','Repair','High','Cooling',60,NULL,'Triaged',now(),now(),now(),now(),now(),NULL,'{}',2);
            """, connection, transaction);
        await seed.ExecuteNonQueryAsync();
        async Task Insert(int minute, int travel, string status)
        {
            await using var command = new NpgsqlCommand("""
                INSERT INTO visits(tenant_id,id,ticket_id,technician_id,starts_at,ends_at,buffer_minutes,area,address,status,version)
                VALUES(md5('A')::uuid,gen_random_uuid(),md5('job')::uuid,md5('missed')::uuid,
                    now()+make_interval(mins=>$1),now()+make_interval(mins=>$1+60),$2,'North','Road',$3,1)
                """, connection, transaction);
            command.Parameters.AddWithValue(minute);
            command.Parameters.AddWithValue(travel);
            command.Parameters.AddWithValue(status);
            await command.ExecuteNonQueryAsync();
        }
        await Insert(0, buffer, "Booked");
        await Insert(0, 0, "Canceled");
        if (allowed) await Insert(offset, 0, "Booked");
        else
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => Insert(offset, 0, "Booked"));
            Assert.Equal("23P01", error.SqlState);
            Assert.Equal("visit_no_overlap", error.ConstraintName);
        }
    }
}
