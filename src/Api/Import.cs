using CRM;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

public record ImportSource(Guid TenantId, Guid Id, string Source, Guid CustomerId, Guid SiteId);
public record ImportRequest(string Csv);
public record ImportRow(int Row, string Source, string Result, Guid? CustomerId = null);
public record ImportReport(int Total, int Ready, int Duplicates, int Invalid, ImportRow[] Rows);

public static partial class Desk
{
    private static async Task<IResult> ImportCustomers(ImportRequest input, DeskDb db, CancellationToken ct, bool apply)
    {
        const string header = "source,name,contact,phone,email,preference,billing,site,address";
        if (string.IsNullOrWhiteSpace(input.Csv) || input.Csv.Length > 1_000_000 || input.Csv.Contains('\0')) return Results.BadRequest();
        using var reader = new TextFieldParser(new StringReader(input.Csv.TrimStart('\uFEFF')));
        reader.SetDelimiters(",");
        var parsed = new List<(string Source, CustomerInput? Data)>();
        try
        {
            if (reader.ReadFields() is not { } headings || !headings.SequenceEqual(header.Split(',')))
                return Results.Problem(statusCode: 400, title: "Expected CSV header " + header);
            while (!reader.EndOfData)
            {
                if (parsed.Count >= 500) return Results.Problem(statusCode: 400, title: "Maximum 500 records.");
                var f = reader.ReadFields()!;
                var data = f.Length == 9 ? new CustomerInput(f[1], f[2], f[3], f[4], f[5], f[6], [new(f[7], f[8])]) : null;
                parsed.Add((f.FirstOrDefault() ?? "", data));
            }
        }
        catch (MalformedLineException) { return Results.Problem(statusCode: 400, title: $"Malformed CSV at line {reader.ErrorLineNumber}"); }
        if (parsed.Count == 0) return Results.BadRequest();
        var sources = parsed.Select(p => p.Source).ToArray();
        var phones = parsed.Where(p => p.Data != null).Select(p => CustomerInput.Digits(p.Data!.Phone)).Where(x => x != "").ToArray();
        var emails = parsed.Where(p => p.Data != null).Select(p => p.Data!.Email.ToLowerInvariant()).Where(x => x != "").ToArray();
        var mapped = await db.Set<ImportSource>().Where(s => sources.Contains(s.Source)).ToDictionaryAsync(s => s.Source, ct);
        var existing = await db.Customers.Where(c => phones.Contains(c.Phone) || emails.Contains(c.Email)).ToArrayAsync(ct);
        var rows = new List<ImportRow>();
        var ready = new List<(string Source, CustomerInput Data)>();
        var keys = new HashSet<string>();
        foreach (var (source, data) in parsed)
        {
            var index = rows.Count + 2;
            if (source.Length is 0 or > 120 || data == null || !data.Valid()) { rows.Add(new(index, source, "Invalid")); continue; }
            var phone = CustomerInput.Digits(data.Phone);
            var email = data.Email.ToLowerInvariant();
            var match = existing.FirstOrDefault(c => (phone != "" && c.Phone == phone) || (email != "" && c.Email == email));
            if (mapped.TryGetValue(source, out var map)) rows.Add(new(index, source, "Mapped", map.CustomerId));
            else if (match != null) rows.Add(new(index, source, "Contact exists", match.Id));
            else if (!keys.Add("source:" + source) || (phone != "" && !keys.Add("phone:" + phone)) || (email != "" && !keys.Add("email:" + email)))
                rows.Add(new(index, source, "Duplicate in CSV"));
            else { rows.Add(new(index, source, "Ready")); ready.Add((source, data)); }
        }
        var invalid = rows.Count(r => r.Result == "Invalid");
        var report = new ImportReport(rows.Count, ready.Count, rows.Count - ready.Count - invalid, invalid, rows.ToArray());
        if (!apply) return Results.Ok(report);
        if (invalid != 0 || ready.Count != rows.Count) return Results.Conflict(report);
        // Save each FK level in one batch inside the desk transaction.
        var tenant = db.Tenant!.Value;
        var sites = new List<Site>();
        var mappings = new List<ImportSource>();
        foreach (var (source, data) in ready)
        {
            var customer = Guid.NewGuid();
            db.Add(new Customer(tenant, customer, data.Name.Trim(), data.Contact.Trim(),
                CustomerInput.Digits(data.Phone), data.Email.Trim().ToLowerInvariant(), data.Preference,
                data.Billing.Trim(), false, 1));
            var site = new Site(tenant, Guid.NewGuid(), customer, data.Sites[0].Name, data.Sites[0].Address, 1);
            sites.Add(site);
            mappings.Add(new ImportSource(tenant, Guid.NewGuid(), source, customer, site.Id));
        }
        await db.SaveChangesAsync(ct);
        db.AddRange(sites);
        await db.SaveChangesAsync(ct);
        db.AddRange(mappings);
        return Results.Ok(new Receipt(Guid.NewGuid()));
    }
}
