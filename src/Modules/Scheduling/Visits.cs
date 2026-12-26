namespace Scheduling;

public record Visit(Guid TenantId, Guid Id, Guid TicketId, Guid TechnicianId, DateTimeOffset StartsAt,
    DateTimeOffset EndsAt, int BufferMinutes, string Area, string Address, string Status, long Version,
    string? ReassignReason)
{
    public DateTimeOffset BusyUntil => EndsAt.AddMinutes(BufferMinutes);
}

public record Booking(Guid TechnicianId, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    long TicketVersion, string Area, long? VisitVersion = null);
public record Confirmation(Visit Visit, long TicketVersion);
public record BookingRequest(Guid TenantId, Guid Actor, string Operation, Guid Id, string Fingerprint, string Response);
