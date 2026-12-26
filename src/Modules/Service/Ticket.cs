namespace Service;

public record Target(int Response, int Resolution);
public record Intake(Guid CustomerId, Guid SiteId, string Channel, string Issue, string Category,
    string Priority, string Skills, int Duration, bool TakeOwnership);
public record Ticket(Guid TenantId, Guid Id, Guid CustomerId, Guid SiteId, string Address, string Reference,
    string Channel, string Issue, string Category, string Priority, string Skills, int Duration, Guid? Owner,
    string State, DateTimeOffset Opened, DateTimeOffset ResponseDue, DateTimeOffset ResolutionDue,
    DateTimeOffset WarnAt, DateTimeOffset ResolutionWarn, DateTimeOffset? Responded, string Policy, long Version, DateTimeOffset? ReviewAt = null, bool Proposed = false)
{
    public string[] Actions => State switch
    {
        "New" => ["Triage", "Cancel"],
        "Triaged" => ["Cancel"],
        "In progress" when Proposed => ["Resolve"],
        "Resolved" => ["Close", "Reopen"],
        "Waiting" => ["Resume", "Cancel"],
        _ => []
    };
}
public record Entry(Guid TenantId, Guid Id, Guid TicketId, Guid Actor, string Kind, string Body, DateTimeOffset Recorded, long Position);
public record TicketChange(long Version, string Action, string Text);
