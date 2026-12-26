using System.Globalization;

namespace Service;

public record BusinessClock(string Timezone, Dictionary<string, string> Hours, DateOnly[] Holidays)
{
    public DateTimeOffset Due(DateTimeOffset opened, int minutes)
    {
        if (minutes <= 0) throw new ArgumentOutOfRangeException(nameof(minutes));
        if (Hours.Count == 0) throw new InvalidOperationException("Configure company hours before intake.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(Timezone);
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(opened, zone).DateTime);
        var remaining = TimeSpan.FromMinutes(minutes);
        for (var i = 0; i < 3660; i++, date = date.AddDays(1))
        {
            if (!Hours.TryGetValue(date.DayOfWeek.ToString(), out var interval) || Holidays.Contains(date)) continue;
            var bounds = interval.Split('-');
            DateTimeOffset Instant(string time)
            {
                var local = date.ToDateTime(TimeOnly.ParseExact(time, "HH:mm", CultureInfo.InvariantCulture));
                while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
                return TimeZoneInfo.ConvertTimeToUtc(local, zone);
            }
            var start = Instant(bounds[0]);
            var end = Instant(bounds[1]);
            if (opened > start) start = opened;
            if (end <= start) continue;
            if (end - start >= remaining) return start + remaining;
            remaining -= end - start;
        }
        throw new InvalidOperationException("Insufficient calendar capacity.");
    }
}
