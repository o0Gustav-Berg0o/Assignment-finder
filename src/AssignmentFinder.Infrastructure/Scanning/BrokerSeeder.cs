using System.Text.Json;
using AssignmentFinder.Domain;
using AssignmentFinder.Infrastructure.Data;
using AssignmentFinder.Scraping;
using AssignmentFinder.Scraping.Connectors;
using Microsoft.EntityFrameworkCore;

namespace AssignmentFinder.Infrastructure.Scanning;

/// <summary>
/// Ensures the built-in set of real broker connectors has a matching Broker row, so a scan
/// finds something to scrape without any manual admin setup. Runs idempotently on every startup:
/// inserts missing brokers by Name, leaves existing ones (and their IsEnabled/LastScrapedAt) alone.
/// </summary>
public class BrokerSeeder(AppDbContext db)
{
    private static readonly IReadOnlyList<Broker> SeedBrokers =
    [
        new Broker
        {
            Name = "Brainville",
            WebsiteUrl = "https://www.brainville.com/en/",
            AssignmentPortalUrl = "https://www.brainville.com/en/RequisitionSearch",
            ConnectorKey = GenericSelectorConnector.ConnectorKey,
            SelectorConfigJson = JsonSerializer.Serialize(new CssSelectorConfig
            {
                ItemSelector = "li.c_card",
                TitleSelector = "h3 a",
                LinkSelector = "h3 a",
                AreaSelector = "div[data-flex] span:nth-of-type(2)",
            }),
        },
        new Broker
        {
            Name = "Cinode Market",
            WebsiteUrl = "https://cinode.com/market",
            AssignmentPortalUrl = "https://cinode.com/market",
            ConnectorKey = GenericSelectorConnector.ConnectorKey,
            SelectorConfigJson = JsonSerializer.Serialize(new CssSelectorConfig
            {
                ItemSelector = "div.requests-list__card",
                TitleSelector = "a.list__heading",
                LinkSelector = "a.list__heading",
                AreaSelector = ".focus__item:has(use[href='#icon-map-pin']) p",
                FetchDetailPage = true,
                DetailDescriptionSelector = "article.split__left .wysiwyg",
            }),
        },
        new Broker
        {
            Name = "TED - Offentliga upphandlingar (IT)",
            WebsiteUrl = "https://ted.europa.eu/",
            AssignmentPortalUrl = null,
            ConnectorKey = TedProcurementConnector.ConnectorKey,
            SelectorConfigJson = null,
        },
        new Broker
        {
            Name = "e-Avrop",
            WebsiteUrl = "https://www.e-avrop.com/",
            AssignmentPortalUrl = "https://www.e-avrop.com/e-Upphandling/Default.aspx",
            ConnectorKey = EAvropConnector.ConnectorKey,
            LoginUrl = "https://www.e-avrop.com/Login.aspx",
            SelectorConfigJson = JsonSerializer.Serialize(new CssSelectorConfig
            {
                ItemSelector = "table#mainContent_tenderGridView tr.rowline",
                TitleSelector = "td:nth-child(1) a",
                LinkSelector = "td:nth-child(1) a",
                DescriptionSelector = "td:nth-child(3)",
                SkillsSelector = "td:nth-child(4)",
            }),
        },
    ];

    public async Task SeedAsync()
    {
        var existingNames = await db.Brokers.Select(b => b.Name).ToListAsync();

        foreach (var broker in SeedBrokers)
        {
            if (!existingNames.Contains(broker.Name))
            {
                db.Brokers.Add(broker);
            }
        }

        await db.SaveChangesAsync();
    }
}
