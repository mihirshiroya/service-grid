using System.Globalization;
namespace Reporting;

public record Detail(Guid Id, string Label, decimal Value, Guid? Technician = null, decimal? Minutes = null);
public record Report(string Metric, DateOnly From, DateOnly Through, DateTimeOffset Cutoff, string Zone, Detail[] Rows)
{
    public int Open => Rows.Count(r => r.Label == "Open");
    public int Canceled => Rows.Count(r => r.Label == "Canceled");
    public int Eligible => Rows.Length - Canceled;
    public decimal? Total => Metric is "cash" or "net-billed" or "visits" ? Rows.Sum(r => r.Value) : Eligible == 0 ? null : decimal.Round(100 * Rows.Sum(r => r.Value) / Eligible, 2);
    public decimal? MedianMinutes
    {
        get
        {
            var a = Rows.Where(r => r.Minutes != null).Select(r => r.Minutes!.Value).Order().ToArray();
            return a.Length == 0 ? null : decimal.Round((a[(a.Length - 1) / 2] + a[a.Length / 2]) / 2, 2);
        }
    }
    public static string Cell(string text)
    {
        var safe = text.TrimStart() is ['=' or '+' or '-' or '@', ..] ? "'" + text : text;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }
    public string Csv() => "Id,Label,Value,Technician,Minutes\r\n" + string.Concat(Rows.Select(r => FormattableString.Invariant($"{r.Id},{Cell(r.Label)},{r.Value},{r.Technician},{r.Minutes}\r\n")));
}
