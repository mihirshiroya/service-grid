using Workforce;

public class CapacityTests
{
    private static readonly DateOnly Friday = new(2026, 1, 2);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly Shift Night = new(DayOfWeek.Friday, new(22, 0), new(6, 0), [new(new(1, 0), new(2, 0))]);
    private static readonly Roster Tech = new("Asha", [new("HVAC", null)], ["North"], [Night]);
    private static Availability Find(int duration, Roster? tech = null, DateOnly[]? holidays = null, Window[]? leave = null)
        => Capacity.Find(Guid.NewGuid(), tech ?? Tech, "hvac", "North", duration, Friday, Friday.AddDays(1), Zone, holidays ?? [], leave ?? []);

    [Fact]
    public void OvernightBreakAndPartialLeaveSplitCapacity()
    {
        var start = Capacity.Instant(Friday, new(22, 0), Zone);
        Assert.True(Tech.Valid());
        Assert.Equal([new Window(start, start.AddHours(3)), new Window(start.AddHours(4), start.AddHours(8))], Find(60).Windows);
        Assert.Equal("Break prevents required duration", Find(300).Reason);
        Assert.Equal("Approved leave", Find(240, leave: [new(start.AddHours(5), start.AddHours(6))]).Reason);
        Assert.Equal("Company holiday", Find(240, holidays: [Friday.AddDays(1)]).Reason);
    }

    [Fact]
    public void SkillMustCoverEntireVisit()
    {
        var tech = Tech with { Skills = [new("HVAC", Friday)] };
        Assert.Single(Find(120, tech).Windows);
        Assert.Equal("Skill expires before visit end", Find(121, tech).Reason);
        Assert.Equal("Missing skill", Find(30, Tech with { Skills = [] }).Reason);
        Assert.Equal("Outside service area", Find(30, Tech with { Areas = [] }).Reason);
    }

    [Fact]
    public void OverlapAcrossWeekBoundaryIsRejected()
    {
        Assert.False((Tech with { Shifts = [Night with { Day = DayOfWeek.Saturday }, new(DayOfWeek.Sunday, new(5, 0), new(9, 0), [])] }).Valid());
    }
}
