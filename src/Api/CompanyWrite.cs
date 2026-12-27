// Keep requests waiting for a busy company out of the connection pool.
// The transaction advisory lock still serializes writes across API replicas.
internal sealed class CompanyWrite : IDisposable
{
    private static readonly Dictionary<Guid, CompanyWrite> Active = [];
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Guid company;
    private int references;
    private CompanyWrite(Guid company) => this.company = company;
    public static async Task<CompanyWrite> Enter(Guid company, CancellationToken ct)
    {
        CompanyWrite entry;
        lock (Active)
        {
            if (!Active.TryGetValue(company, out entry!)) Active[company] = entry = new(company);
            entry.references++;
        }
        try { await entry.gate.WaitAsync(ct); return entry; }
        catch { entry.Drop(); throw; }
    }
    private void Drop()
    {
        lock (Active)
        {
            if (--references == 0) { Active.Remove(company); gate.Dispose(); }
        }
    }
    public void Dispose() { gate.Release(); Drop(); }
}
