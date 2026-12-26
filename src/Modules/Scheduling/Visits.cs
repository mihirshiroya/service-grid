namespace Scheduling;

public record Visit(Guid TenantId, Guid Id, Guid TicketId, Guid TechnicianId, DateTimeOffset StartsAt,
    DateTimeOffset EndsAt, int BufferMinutes, string Area, string Address, string Status, long Version,
    string? ReassignReason, string Parts = "", string Instructions = "")
{
    public DateTimeOffset BusyUntil => EndsAt.AddMinutes(BufferMinutes);
}

public record Booking(Guid TechnicianId, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    long TicketVersion, string Area, long? VisitVersion = null, string? Parts = null, string? Instructions = null);
public record Confirmation(Visit Visit, long TicketVersion);
public record BookingRequest(Guid TenantId, Guid Actor, string Operation, Guid Id, string Fingerprint, string Response);

public record FieldContact(Guid VisitId, string Contact, string Phone, string Email, string Issue);
public record FieldVisit(Guid TenantId, int BufferMinutes, Guid Id, Guid TicketId, Guid TechnicianId, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    string Status, long Version, string Address, string Area, string Parts, string Instructions, FieldContact Details);
