using System.Net.Mail;
using System.Text.RegularExpressions;

namespace CRM;

public record SiteInput(string Name, string Address)
{
    public bool Valid() => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 120 &&
        !string.IsNullOrWhiteSpace(Address) && Address.Length <= 500;
}

public record CustomerInput(string Name, string Contact, string Phone, string Email,
    string Preference, string Billing, SiteInput[] Sites, bool ConfirmDuplicate = false)
{
    public static string Digits(string value)
    {
        var digits = Regex.Replace(value, "[^0-9]", "");
        return digits.Length == 10 && !value.StartsWith('+') ? "91" + digits : digits;
    }

    public bool Valid() => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 160 &&
        !string.IsNullOrWhiteSpace(Contact) && Contact.Length <= 160 &&
        Billing is { Length: <= 500 } && Sites is { Length: <= 50 } && Sites.All(s => s is not null && s.Valid()) &&
        Phone is { Length: <= 32 } && Email is { Length: <= 254 } &&
        (Phone == "" || (Regex.IsMatch(Phone, @"^\+?[0-9 ()-]+$") && Digits(Phone).Length is >= 7 and <= 15)) &&
        (Email == "" || (MailAddress.TryCreate(Email, out var mail) && mail.Address == Email)) &&
        (Preference == "Email" && Email != "" || Preference is "Phone" or "WhatsApp" && Phone != "");
}

public record Customer(Guid TenantId, Guid Id, string Name, string Contact, string Phone, string Email,
    string Preference, string Billing, bool Archived, long Version);
public record Site(Guid TenantId, Guid Id, Guid CustomerId, string Name, string Address, long Version);
public record CustomerView(Customer Customer, Site[] Sites);
