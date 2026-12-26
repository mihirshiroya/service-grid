namespace Workforce;

public record Skill(string Name, DateOnly? Through);
public record Rest(TimeOnly Start, TimeOnly End);
public record Shift(DayOfWeek Day, TimeOnly Start, TimeOnly End, Rest[] Breaks);
public record Window(DateTimeOffset Start, DateTimeOffset End)
{
    public bool Contains(DateTimeOffset time) => Start <= time && time < End;

    public IEnumerable<Window> Except(Window block)
    {
        if (block.End <= Start || block.Start >= End) { yield return this; yield break; }
        if (Start < block.Start) yield return new(Start, block.Start);
        if (End > block.End) yield return new(block.End, End);
    }
}

public record Roster(string Name, Skill[] Skills, string[] Areas, Shift[] Shifts)
{
    public bool Valid()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 120 ||
            Skills is not { Length: <= 100 } || Areas is not { Length: <= 100 } || Shifts is not { Length: <= 50 } ||
            Skills.Any(s => s is null || string.IsNullOrWhiteSpace(s.Name) || s.Name.Length > 100) ||
            Skills.Select(s => s.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Skills.Length ||
            Areas.Any(a => string.IsNullOrWhiteSpace(a) || a.Length > 100)) return false;
        var slots = new List<Window>();
        foreach (var shift in Shifts)
        {
            if (shift is null || !Enum.IsDefined(shift.Day) || shift.Start == shift.End || shift.Breaks is not { Length: <= 20 } ||
                shift.Breaks.Any(b => b is null || b.Start == b.End)) return false;
            var date = new DateOnly(2026, 1, 4).AddDays((int)shift.Day);
            var slot = Capacity.Expand(date, shift, TimeZoneInfo.Utc);
            if (slot.Breaks.Any(b => b.Start < slot.Span.Start || b.End > slot.Span.End || b.Start >= b.End)) return false;
            slots.Add(slot.Span);
            slots.Add(new(slot.Span.Start.AddDays(7), slot.Span.End.AddDays(7)));
        }
        var sorted = slots.OrderBy(s => s.Start).ToArray();
        return sorted.Zip(sorted.Skip(1)).All(pair => pair.First.End <= pair.Second.Start);
    }
}

public record DatedShift(Window Span, Window[] Breaks);
public record Availability(Guid Employee, string Name, Window[] Windows, string? Reason);

public static class Capacity
{
    public static DateTimeOffset Instant(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time);
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    public static DatedShift Expand(DateOnly date, Shift shift, TimeZoneInfo zone)
    {
        DateTimeOffset At(TimeOnly time) => Instant(time < shift.Start ? date.AddDays(1) : date, time, zone);
        return new(new(At(shift.Start), At(shift.End)), shift.Breaks.Select(b => new Window(At(b.Start), At(b.End))).ToArray());
    }

    public static IEnumerable<DatedShift> ExpandRange(Roster roster, DateOnly from, DateOnly through, TimeZoneInfo zone)
    {
        for (var date = from.AddDays(-1); date <= through; date = date.AddDays(1))
            foreach (var shift in roster.Shifts.Where(s => s.Day == date.DayOfWeek))
                yield return Expand(date, shift, zone);
    }

    public static Availability Find(Guid employee, Roster roster, string skill, string area, int minutes,
        DateOnly from, DateOnly through, TimeZoneInfo zone, DateOnly[] holidays, Window[] leave)
    {
        Availability No(string reason) => new(employee, roster.Name, [], reason);
        var grant = roster.Skills.SingleOrDefault(s => s.Name.Trim().Equals(skill.Trim(), StringComparison.OrdinalIgnoreCase));
        if (grant is null) return No("Missing skill");
        if (!roster.Areas.Any(a => a.Trim().Equals(area.Trim(), StringComparison.OrdinalIgnoreCase))) return No("Outside service area");
        if (grant.Through < from) return No("Skill expired");
        var start = Instant(from, TimeOnly.MinValue, zone);
        var end = Instant(through.AddDays(1), TimeOnly.MinValue, zone);
        var shifts = ExpandRange(roster, from, through, zone).Where(s => s.Span.Start < end && s.Span.End > start).ToArray();
        if (shifts.Length == 0) return No("No scheduled shift");
        var windows = shifts.Select(s => new Window(s.Span.Start < start ? start : s.Span.Start, s.Span.End > end ? end : s.Span.End))
            .Where(w => w.End - w.Start >= TimeSpan.FromMinutes(minutes)).ToArray();
        if (windows.Length == 0) return No("Shift too short");
        Window[] Cut(IEnumerable<Window> blocks)
        {
            foreach (var block in blocks) windows = windows.SelectMany(w => w.Except(block))
                .Where(w => w.End - w.Start >= TimeSpan.FromMinutes(minutes)).ToArray();
            return windows;
        }
        if (grant.Through is DateOnly expiry && expiry < through &&
            Cut([new(Instant(expiry.AddDays(1), TimeOnly.MinValue, zone), end)]).Length == 0) return No("Skill expires before visit end");
        if (Cut(holidays.Where(d => d >= from && d <= through).Select(d => new Window(Instant(d, default, zone),
            Instant(d.AddDays(1), default, zone)))).Length == 0) return No("Company holiday");
        if (Cut(shifts.SelectMany(s => s.Breaks)).Length == 0) return No("Break prevents required duration");
        if (Cut(leave).Length == 0) return No("Approved leave");
        return new(employee, roster.Name, windows.OrderBy(w => w.Start).ToArray(), null);
    }
}
