using Microsoft.EntityFrameworkCore;
using Tenancy;

public class TenancyModel
{
    [Fact]
    public void MembershipIsUniqueWithinCompany()
    {
        using var db = new TenancyDb(new DbContextOptionsBuilder<TenancyDb>()
            .UseNpgsql("Host=localhost").Options);
        var entity = db.Model.FindEntityType(typeof(Membership))!;
        Assert.Equal(["TenantId", "Id"], entity.FindPrimaryKey()!.Properties.Select(p => p.Name));
        Assert.Contains(entity.GetIndexes(), i => i.IsUnique &&
            i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "IdentityId"]));
        Assert.Equal(2, entity.GetForeignKeys().Count());
    }
}
