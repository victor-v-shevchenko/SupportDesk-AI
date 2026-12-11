using SupportDesk.Core.Tickets;
using SupportDesk.Data.Seeding;

namespace SupportDesk.UnitTests.Seeding;

public class SeedDateShiftTests
{
    private static readonly DateTimeOffset Newest = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<string, DateTimeOffset> Empty = [];

    private static readonly SeedTicket[] Tickets = [Ticket("T-1001", Newest.AddDays(-4)), Ticket("T-1002", Newest)];

    [Theory]
    [InlineData("2026-10-30T09:00:00Z", 0)]
    [InlineData("2026-12-11T08:59:59Z", 41)]
    [InlineData("2026-12-11T09:00:00Z", 42)]
    // A clock before the seed dates moves them back, so no ticket is in the future
    [InlineData("2026-10-29T10:00:00Z", -1)]
    public void A_new_database_gets_whole_days_up_to_the_newest_ticket(string now, int days)
    {
        var time = DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(TimeSpan.FromDays(days), SeedDateShift.For(Tickets, Empty, time));
    }

    [Fact]
    public void A_seeded_database_keeps_the_shift_of_a_stored_seed_ticket()
    {
        var stored = new Dictionary<string, DateTimeOffset> { ["T-1002"] = Newest.AddDays(5), ["T-2000"] = Newest.AddDays(99) };

        Assert.Equal(TimeSpan.FromDays(5), SeedDateShift.For(Tickets, stored, Newest.AddDays(300)));
    }

    [Fact]
    public void Without_seed_tickets_nothing_moves()
    {
        Assert.Equal(TimeSpan.Zero, SeedDateShift.For([], Empty, Newest.AddDays(300)));
    }

    private static SeedTicket Ticket(string number, DateTimeOffset createdAt) =>
        new(number, "Subject", "Body", "Jo Doe", null, TicketStatus.Open, createdAt, Category.Other, Priority.Low);
}
