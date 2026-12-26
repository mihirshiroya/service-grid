using Service;

public class CalendarTests
{
    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 6)]
    public void WeekendAndHolidayDoNotConsumeAllowance(bool holiday, int expectedDay)
    {
        var hours = Enum.GetValues<DayOfWeek>().Where(d => d is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .ToDictionary(d => d.ToString(), _ => "09:00-17:00");
        var clock = new BusinessClock("Asia/Kolkata", hours, holiday ? [new DateOnly(2026, 1, 5)] : []);
        var friday = new DateTimeOffset(2026, 1, 2, 16, 30, 0, TimeSpan.FromMinutes(330));
        Assert.Equal(new DateTimeOffset(2026, 1, expectedDay, 10, 30, 0, friday.Offset), clock.Due(friday, 120));
        Assert.Equal(friday.AddMinutes(30), clock.Due(friday, 30));
    }

    [Fact]
    public void EmptyHoursRequireConfiguration()
    {
        Assert.Throws<InvalidOperationException>(() => new BusinessClock("UTC", new(), []).Due(DateTimeOffset.UtcNow, 60));
    }
}
