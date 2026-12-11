using Microsoft.Extensions.Options;
using SupportDesk.Data.Seeding;

namespace SupportDesk.UnitTests.Seeding;

public class SeedOrderStatusServiceTests
{
    private readonly SeedDateShift _shift = new();
    private readonly SeedOrderStatusService _orders;

    public SeedOrderStatusServiceTests() =>
        _orders = new(Options.Create(new SeedOptions { Path = Path.Combine(AppContext.BaseDirectory, "seed") }), _shift);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Finds_a_seeded_order()
    {
        var order = await _orders.FindAsync("KO-205002", Ct);

        Assert.NotNull(order);
        Assert.Equal("Delayed", order.Status);
        Assert.Equal("FedEx", order.Carrier);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 7, 30, 0, TimeSpan.Zero), order.LastUpdate);
        Assert.StartsWith("Weather delay", order.LastEvent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_last_update_moves_with_the_seed_dates()
    {
        _shift.Value = TimeSpan.FromDays(40);

        var order = await _orders.FindAsync("KO-205002", Ct);

        Assert.Equal(new DateTimeOffset(2026, 12, 4, 7, 30, 0, TimeSpan.Zero), order!.LastUpdate);
    }

    [Theory]
    [InlineData("KO-208815")]
    [InlineData("ko-205002")]
    public async Task An_order_not_in_the_file_is_null(string orderNumber)
    {
        Assert.Null(await _orders.FindAsync(orderNumber, Ct));
    }

    [Fact]
    public async Task A_failed_load_is_tried_again_on_the_next_lookup()
    {
        var folder = Directory.CreateTempSubdirectory("seed-").FullName;
        try
        {
            var orders = new SeedOrderStatusService(Options.Create(new SeedOptions { Path = folder }), _shift);
            await Assert.ThrowsAsync<FileNotFoundException>(() => orders.FindAsync("KO-205002", Ct));

            File.Copy(Path.Combine(AppContext.BaseDirectory, "seed", SeedFiles.OrdersFile), Path.Combine(folder, SeedFiles.OrdersFile));

            Assert.NotNull(await orders.FindAsync("KO-205002", Ct));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
