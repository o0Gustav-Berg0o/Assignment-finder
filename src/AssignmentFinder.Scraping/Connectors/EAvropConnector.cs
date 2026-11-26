using System.Text.Json;
using AngleSharp;
using AngleSharp.Dom;
using AssignmentFinder.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Playwright;

namespace AssignmentFinder.Scraping.Connectors;

/// <summary>
/// Scrapes e-Avrop's combined public-procurement listing (e-Upphandling/Default.aspx), using the
/// same CssSelectorConfig shape as GenericSelectorConnector. Unlike that connector this one drives
/// a headless browser so it can log in first when Broker.LoginUsername/LoginPasswordEncrypted are
/// set - e-Avrop's own two-step login form (username, then password) - before reading the listing,
/// so a configured account also sees whatever that account is privately entitled to. With no
/// credentials configured it behaves exactly like an anonymous visitor (same public list).
/// </summary>
public class EAvropConnector(IDataProtectionProvider dataProtectionProvider) : IAssignmentConnector
{
    public const string ConnectorKey = "e-avrop";

    // Must match BrokerCredentialProtector's purpose string so this connector can decrypt the
    // same Broker.LoginPasswordEncrypted value the admin UI encrypted it with.
    private const string CredentialProtectorPurpose = "AssignmentFinder.BrokerCredentials.v1";

    private static readonly IBrowsingContext browsingContext =
        AngleSharp.BrowsingContext.New(Configuration.Default);

    public string Key => ConnectorKey;

    public async Task<IReadOnlyList<ScrapedAssignment>> FetchAsync(Broker broker, CancellationToken ct)
    {
        var config = GetConfig(broker);
        var listingUrl = broker.AssignmentPortalUrl ?? broker.WebsiteUrl;

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
        });
        var page = await browser.NewPageAsync();

        if (!string.IsNullOrWhiteSpace(broker.LoginUsername) && !string.IsNullOrWhiteSpace(broker.LoginPasswordEncrypted))
        {
            await LogInAsync(page, broker);
        }

        await page.GotoAsync(listingUrl);
        await page.WaitForSelectorAsync(config.ItemSelector, new PageWaitForSelectorOptions { Timeout = 15_000 });

        var listResults = CssSelectorParser.Parse(broker, await LoadDocumentAsync(page, ct), config);

        if (!config.FetchDetailPage ||
            (string.IsNullOrWhiteSpace(config.DetailDescriptionSelector) && string.IsNullOrWhiteSpace(config.DetailSkillsSelector)))
        {
            return listResults;
        }

        var enriched = new List<ScrapedAssignment>(listResults.Count);
        foreach (var item in listResults)
        {
            await Task.Delay(config.DetailFetchDelayMs ?? 300, ct);

            try
            {
                await page.GotoAsync(item.Url);
                var detailDocument = await LoadDocumentAsync(page, ct);

                var description = CssSelectorParser.GetOptionalText(detailDocument.DocumentElement, config.DetailDescriptionSelector);
                var skills = CssSelectorParser.GetOptionalText(detailDocument.DocumentElement, config.DetailSkillsSelector);

                enriched.Add(item with
                {
                    Description = description ?? item.Description,
                    Skills = skills ?? item.Skills,
                });
            }
            catch
            {
                // Keep the list-page data for this one item rather than failing the whole scan
                // over a single broken/unreachable detail page.
                enriched.Add(item);
            }
        }

        return enriched;
    }

    private async Task LogInAsync(IPage page, Broker broker)
    {
        var password = dataProtectionProvider
            .CreateProtector(CredentialProtectorPurpose)
            .Unprotect(broker.LoginPasswordEncrypted!);

        var loginUrl = new Uri(new Uri(broker.WebsiteUrl), "/Login.aspx").ToString();
        await page.GotoAsync(loginUrl);

        await page.FillAsync("#mainContent_ctl00_username", broker.LoginUsername!);
        await page.ClickAsync("#NextButton");

        await page.WaitForSelectorAsync("#mainContent_ctl00_password", new PageWaitForSelectorOptions { Timeout = 10_000 });
        await page.FillAsync("#mainContent_ctl00_password", password);
        await page.ClickAsync("#verify");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task<IDocument> LoadDocumentAsync(IPage page, CancellationToken ct)
    {
        var html = await page.ContentAsync();
        return await browsingContext.OpenAsync(req => req.Content(html), ct);
    }

    private static CssSelectorConfig GetConfig(Broker broker)
    {
        if (string.IsNullOrWhiteSpace(broker.SelectorConfigJson))
        {
            throw new InvalidOperationException(
                $"Broker '{broker.Name}' uses the e-avrop connector but has no SelectorConfigJson configured.");
        }

        return JsonSerializer.Deserialize<CssSelectorConfig>(broker.SelectorConfigJson)
            ?? throw new InvalidOperationException($"Could not parse SelectorConfigJson for broker '{broker.Name}'.");
    }
}
