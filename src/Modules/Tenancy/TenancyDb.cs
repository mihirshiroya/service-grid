using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Tenancy;

public enum Role { Administrator, Manager, Technician, Accountant }

[Table("identities")]
public record Identity([property: Column("id")] Guid Id,
    [property: Column("issuer")] string Issuer, [property: Column("subject")] string Subject);

[Table("companies")]
public record Company([property: Column("tenant_id")] Guid TenantId,
    [property: Column("name")] string Name);

[Table("memberships")]
public record Membership([property: Column("tenant_id")] Guid TenantId,
    [property: Column("id")] Guid Id, [property: Column("identity_id")] Guid IdentityId,
    [property: Column("role")] Role Role, [property: Column("active")] bool Active);

public sealed class TenancyDb(DbContextOptions<TenancyDb> options) : DbContext(options)
{
    private Guid? Selected { get; set; }
    private bool Lookup { get; set; }
    private string? Issuer { get; set; }
    private string? Subject { get; set; }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Identity>().HasIndex(i => new { i.Issuer, i.Subject }).IsUnique();
        model.Entity<Identity>().HasQueryFilter(i => i.Issuer == Issuer && i.Subject == Subject);
        model.Entity<Company>().HasKey(c => c.TenantId);
        model.Entity<Company>().HasQueryFilter(c => c.TenantId == Selected);
        var membership = model.Entity<Membership>();
        membership.HasKey(m => new { m.TenantId, m.Id });
        membership.HasIndex(m => new { m.TenantId, m.IdentityId }).IsUnique();
        membership.Property(m => m.Role).HasConversion<string>();
        membership.HasOne<Identity>().WithMany().HasForeignKey(m => m.IdentityId);
        membership.HasOne<Company>().WithMany().HasForeignKey(m => m.TenantId);
        membership.HasQueryFilter(m => m.Active && (Lookup || m.TenantId == Selected)
            && Set<Identity>().Any(i => i.Id == m.IdentityId));
    }

    public async Task<Membership[]> ReadAsync(string issuer, string subject, Guid? selected, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        await using var transaction = await Database.BeginTransactionAsync(ct);
        try
        {
            Issuer = issuer;
            Subject = subject;
            Selected = selected;
            Lookup = selected is null;
            await Database.ExecuteSqlInterpolatedAsync($"""
                SELECT set_config('app.issuer',{issuer},true),
                       set_config('app.subject',{subject},true),
                       set_config('app.lookup',{(Lookup ? "on" : "off")},true),
                       set_config('app.tenant_id',{selected.ToString()},true)
                """, ct);
            var rows = await Set<Membership>().AsNoTracking().ToArrayAsync(ct);
            await transaction.CommitAsync(ct);
            return rows;
        }
        finally
        {
            Issuer = Subject = null;
            Selected = null;
            Lookup = false;
        }
    }
}
