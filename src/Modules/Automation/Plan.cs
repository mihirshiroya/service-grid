namespace Automation;

public record SchedulePlan(Guid CustomerId, Guid SiteId, DateOnly Starts, DateOnly Ends, int Months, int LeadDays, string Description);
public record Plan(Guid TenantId, Guid Id, Guid CustomerId, Guid SiteId, DateOnly Starts, DateOnly Ends, int Months, int LeadDays, string Description, int Generated, bool Paused)
{
    public DateOnly[] Preview => Enumerable.Range(Generated, 3).Select(i => Starts.AddMonths(i * Months)).TakeWhile(d => d <= Ends).ToArray();
}
public record Occurrence(Guid TenantId, Guid Id, Guid PlanId, DateOnly Due);
public record SlaAlert(Guid TenantId, Guid Id, Guid TicketId, string Target, string Stage, DateTimeOffset Recorded);
public record AutomationBoard(Plan[] Plans, SlaAlert[] Alerts);
