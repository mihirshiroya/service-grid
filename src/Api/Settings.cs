using System.Security.Claims;
using System.Text.Json;
using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tenancy;

public record Profile(string DisplayName, string LegalName, string Timezone, Dictionary<string, string> Hours,
    DateOnly[] Holidays, string Accent, string Support, byte[]? Logo, long Version)
{
    public bool Valid()
    {
        if (string.IsNullOrWhiteSpace(DisplayName) || DisplayName.Length > 120 ||
            string.IsNullOrWhiteSpace(LegalName) || LegalName.Length > 200 ||
            string.IsNullOrWhiteSpace(Timezone) || !TimeZoneInfo.TryFindSystemTimeZoneById(Timezone, out _) ||
            Holidays is null || Holidays.Length > 366 || Holidays.Distinct().Count() != Holidays.Length ||
            Hours is null || Hours.Count > 7 || Version < 1 ||
            Accent is null || !Regex.IsMatch(Accent, @"\A#[a-fA-F0-9]{6}\z") ||
            !MailAddress.TryCreate(Support, out var address) || address.Address != Support) return false;
        if (Logo is not null && (Logo.Length is < 24 or > 131072 ||
            !Logo.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))) return false;
        foreach (var (day, range) in Hours)
        {
            if (!Enum.GetNames<DayOfWeek>().Contains(day) || range is null ||
                !Regex.IsMatch(range, @"\A([01]\d|2[0-3]):[0-5]\d-([01]\d|2[0-3]):[0-5]\d\z") ||
                string.CompareOrdinal(range[..5], range[6..]) >= 0) return false;
        }
        return true;
    }
}

public static partial class Companies
{
    private static void MapSettings(RouteGroupBuilder api)
    {
        api.MapGet("/settings", async (HttpContext ctx, TenancyDb db, CancellationToken ct) =>
        {
            if (!ctx.User.HasClaim("amr", "mfa") || !Guid.TryParse(ctx.User.FindFirstValue("company"), out var tenant))
                return Results.Forbid();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await SetContext(ctx, db, tenant, ct);
            try
            {
                var json = await db.Database.SqlQueryRaw<string>("SELECT read_settings() AS \"Value\"").SingleAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(JsonSerializer.Deserialize<Profile>(json, JsonSerializerOptions.Web));
            }
            catch (PostgresException e) when (e.SqlState == "SG403") { return Results.Forbid(); }
        }).WithName("Profile").Produces<Profile>();
        api.MapPut("/settings", (Profile profile, HttpContext ctx, TenancyDb db, CancellationToken ct) =>
        {
            if (!profile.Valid()) return Task.FromResult(Results.BadRequest());
            var json = JsonSerializer.Serialize(profile, JsonSerializerOptions.Web);
            return Execute(ctx, db, null, $"SELECT update_settings({json}::jsonb) AS \"Value\"", ct);
        }).WithName("UpdateProfile").Produces<Receipt>();
    }
}
