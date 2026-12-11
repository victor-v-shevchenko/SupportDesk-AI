using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.Api.Endpoints;
using SupportDesk.Core.Orders;
using SupportDesk.Data;
using SupportDesk.Data.Seeding;

namespace SupportDesk.IntegrationTests;

[Collection(PostgresCollectionDefinition.Name)]
public class SeedingTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Fresh_database_is_seeded_with_every_ticket_and_article()
    {
        await using var api = await SeededApi.StartAsync(postgres, Ct);
        await api.Client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);

        await using var db = api.CreateDbContext();
        var seedTickets = await SeedFiles.ReadTicketsAsync(SeedPath.Value, Ct);
        var seedArticles = await SeedFiles.ReadArticlesAsync(SeedPath.Value, Ct);
        Assert.Equal(seedTickets.Select(t => t.Number).Order(), (await db.Tickets.Select(t => t.Number).ToListAsync(Ct)).Order());
        Assert.Equal(seedArticles.Select(a => a.Slug).Order(), (await db.Articles.Select(a => a.Slug).ToListAsync(Ct)).Order());

        var stored = await db.Tickets.SingleAsync(t => t.Number == seedTickets[0].Number, Ct);
        Assert.Equal(seedTickets[0].Body, stored.Body);
    }

    [Fact]
    public async Task Fresh_database_gets_recent_dates_with_tickets_and_orders_moved_together()
    {
        await using var api = await SeededApi.StartAsync(postgres, Ct);
        await api.Client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);

        await using var db = api.CreateDbContext();
        var newest = await db.Tickets.MaxAsync(t => t.CreatedAt, Ct);
        Assert.InRange(DateTimeOffset.UtcNow - newest, TimeSpan.Zero, TimeSpan.FromDays(1) + TimeSpan.FromMinutes(5));
        await AssertOrderKeepsItsDistanceAsync(api.Factory.Services, db);
    }

    [Fact]
    public async Task Restart_keeps_order_dates_in_step_with_the_tickets_already_stored()
    {
        await using var first = await SeededApi.StartAsync(postgres, Ct);
        await first.Client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);
        await using var db = first.CreateDbContext();
        // As if the database had been seeded ten days ago
        await db.Tickets.ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedAt, t => t.CreatedAt.AddDays(-10)), Ct);
        await db.Tickets.Where(t => t.Number == "T-1005").ExecuteDeleteAsync(Ct);

        await using var second = new ApiFactory(first.ConnectionString, "Development");
        using var client = second.CreateClient();
        await client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);

        await AssertOrderKeepsItsDistanceAsync(second.Services, db);
        // A ticket added back later gets its place among the others, not a date of its own
        var dates = await db.Tickets.OrderBy(t => t.Number).Select(t => t.CreatedAt).ToListAsync(Ct);
        Assert.Equal(dates.Order(), dates);
    }

    /// <summary>T-1002 and its order are as far apart as in the seed files.</summary>
    private static async Task AssertOrderKeepsItsDistanceAsync(IServiceProvider services, SupportDeskDbContext db)
    {
        var seedTicket = (await SeedFiles.ReadTicketsAsync(SeedPath.Value, Ct)).Single(t => t.Number == "T-1002");
        var seedOrder = (await SeedFiles.ReadOrdersAsync(SeedPath.Value, Ct)).Single(o => o.OrderNumber == seedTicket.OrderNumber);
        var created = await db.Tickets.Where(t => t.Number == "T-1002").Select(t => t.CreatedAt).SingleAsync(Ct);

        var order = await services.GetRequiredService<IOrderStatusService>().FindAsync(seedOrder.OrderNumber, Ct);

        Assert.Equal(seedTicket.CreatedAt - seedOrder.LastUpdate, created - order!.LastUpdate);
    }

    [Fact]
    public async Task Restarting_does_not_duplicate_seed_data()
    {
        await using var first = await SeededApi.StartAsync(postgres, Ct);
        await first.Client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);

        await using (var second = new ApiFactory(first.ConnectionString, "Development"))
        {
            using var client = second.CreateClient();
            await client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);
        }

        await using var db = first.CreateDbContext();
        Assert.Equal((await SeedFiles.ReadTicketsAsync(SeedPath.Value, Ct)).Count, await db.Tickets.CountAsync(Ct));
        Assert.Equal((await SeedFiles.ReadArticlesAsync(SeedPath.Value, Ct)).Count, await db.Articles.CountAsync(Ct));
    }

    [Fact]
    public async Task Restart_adds_back_a_missing_ticket_and_restores_a_changed_article()
    {
        await using var first = await SeededApi.StartAsync(postgres, Ct);
        await first.Client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);
        await using (var db = first.CreateDbContext())
        {
            await db.Tickets.Where(t => t.Number == "T-1005").ExecuteDeleteAsync(Ct);
            await db.Tickets.Where(t => t.Number == "T-1006").ExecuteUpdateAsync(s => s.SetProperty(t => t.Subject, "Edited by an agent"), Ct);
            await db.Articles.Where(a => a.Slug == "refunds").ExecuteUpdateAsync(s => s.SetProperty(a => a.BodyMarkdown, "stale"), Ct);
        }

        await using (var second = new ApiFactory(first.ConnectionString, "Development"))
        {
            using var client = second.CreateClient();
            await client.GetAsync(new Uri("/api/health", UriKind.Relative), Ct);
        }

        await using var check = first.CreateDbContext();
        var seedTickets = await SeedFiles.ReadTicketsAsync(SeedPath.Value, Ct);
        Assert.Equal(seedTickets.Count, await check.Tickets.CountAsync(Ct));
        Assert.True(await check.Tickets.AnyAsync(t => t.Number == "T-1005", Ct));
        // Tickets are user data: an existing one is never overwritten from the file
        Assert.Equal("Edited by an agent", (await check.Tickets.SingleAsync(t => t.Number == "T-1006", Ct)).Subject);
        var refunds = await check.Articles.SingleAsync(a => a.Slug == "refunds", Ct);
        Assert.StartsWith("This article explains how long refunds take", refunds.BodyMarkdown, StringComparison.Ordinal);
        Assert.Equal((await SeedFiles.ReadArticlesAsync(SeedPath.Value, Ct)).Count, await check.Articles.CountAsync(Ct));
    }

    [Fact]
    public async Task Two_instances_starting_at_once_seed_once_without_failing()
    {
        var connectionString = await postgres.CreateDatabaseAsync(Ct);
        await using var first = new ApiFactory(connectionString, "Development");
        await using var second = new ApiFactory(connectionString, "Development");

        // CreateClient starts the host, which migrates and seeds
        await Task.WhenAll(Task.Run(first.CreateClient, Ct), Task.Run(second.CreateClient, Ct));

        await using var db = TestDatabase.CreateDbContext(connectionString);
        Assert.Equal((await SeedFiles.ReadTicketsAsync(SeedPath.Value, Ct)).Count, await db.Tickets.CountAsync(Ct));
        Assert.Equal((await SeedFiles.ReadArticlesAsync(SeedPath.Value, Ct)).Count, await db.Articles.CountAsync(Ct));
    }

    [Fact]
    public async Task New_tickets_are_numbered_after_the_seeded_ones()
    {
        await using var api = await SeededApi.StartAsync(postgres, Ct);

        var response = await api.Client.PostAsJsonAsync(
            new Uri("/api/tickets", UriKind.Relative),
            new CreateTicketRequest("Where is my order?", "It hasn't arrived.", "Jo Doe", null),
            Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<TicketDetailResponse>(JsonDefaults.Options, Ct);
        var highest = (await SeedFiles.ReadTicketsAsync(SeedPath.Value, Ct)).Max(t => int.Parse(t.Number[2..], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal($"T-{highest + 1}", created?.Number);
    }
}
