namespace Service;

public record Target(int Response, int Resolution);
public record Intake(Guid CustomerId, Guid SiteId, string Channel, string Issue, string Category,
    string Priority, string Skills, int Duration, bool TakeOwnership, Guid? RepeatOf = null);
public record Ticket(Guid TenantId, Guid Id, Guid CustomerId, Guid SiteId, string Address, string Reference,
    string Channel, string Issue, string Category, string Priority, string Skills, int Duration, Guid? Owner,
    string State, DateTimeOffset Opened, DateTimeOffset ResponseDue, DateTimeOffset ResolutionDue,
    DateTimeOffset WarnAt, DateTimeOffset ResolutionWarn, DateTimeOffset? Responded, string Policy, long Version, DateTimeOffset? ReviewAt = null, bool Proposed = false, Guid? RepeatOf = null, bool Resumed = false)
{
    public string[] Actions => State switch
    {
        "New" => ["Triage", "Cancel"],
        "Triaged" => ["Cancel"],
        "Scheduled" => ["Cancel"],
        "In progress" when Proposed || Resumed => ["Resolve", "Cancel"],
        "In progress" => ["Cancel"],
        "Resolved" => ["Close", "Reopen"],
        "Waiting" => ["Resume", "Cancel"],
        _ => []
    };
}
public record Entry(Guid TenantId, Guid Id, Guid TicketId, Guid Actor, string Kind, string Body, DateTimeOffset Recorded, long Position);
public record TicketChange(long Version, string Action, string Text);
