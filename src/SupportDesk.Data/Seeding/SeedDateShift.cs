namespace SupportDesk.Data.Seeding;

/// <summary>
/// How far the dates in <c>seed/</c> are moved, so the sample data looks recent whenever a database is first seeded
/// (PLAN.md 4). <see cref="SupportDeskSeeder"/> sets it at startup, before the first request; orders aren't stored, so
/// <see cref="SeedOrderStatusService"/> applies it on each lookup. Zero until then, and outside Development, where nothing
/// is seeded. Registered as a singleton.
/// </summary>
public sealed class SeedDateShift
{
    public TimeSpan Value { get; set; }

    /// <summary>
    /// The shift for <paramref name="tickets"/>. A database that already has one of them keeps the shift it was seeded with,
    /// so orders and tickets added later stay in step with the stored ones. A new database gets whole days, which keeps the
    /// times of day and puts the newest ticket within the last 24 hours. The stored shift is worked out against the dates in
    /// the file, so editing those dates moves the orders of databases seeded earlier.
    /// </summary>
    public static TimeSpan For(IReadOnlyList<SeedTicket> tickets, IReadOnlyDictionary<string, DateTimeOffset> storedDates, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        ArgumentNullException.ThrowIfNull(storedDates);

        if (tickets.Count == 0)
        {
            return TimeSpan.Zero;
        }

        return tickets.FirstOrDefault(t => storedDates.ContainsKey(t.Number)) is { } stored
            ? storedDates[stored.Number] - stored.CreatedAt
            : TimeSpan.FromDays(Math.Floor((now - tickets.Max(t => t.CreatedAt)).TotalDays));
    }
}
