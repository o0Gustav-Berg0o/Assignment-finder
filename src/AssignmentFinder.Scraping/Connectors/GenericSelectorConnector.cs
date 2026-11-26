using System.Text.Json;
using AngleSharp.Dom;
using AssignmentFinder.Domain;

namespace AssignmentFinder.Scraping.Connectors;

/// <summary>
/// Scrapes any broker whose listing page has simple, server-rendered markup describable with a
/// handful of CSS selectors (see <see cref="CssSelectorConfig"/>, stored on Broker.SelectorConfigJson).
/// This is the connector for the common case; brokers with JS-rendered SPAs or unusually complex
/// markup get a bespoke connector class instead (see PlaywrightConnectorBase).
/// </summary>
public class GenericSelectorConnector(IHttpClientFactory httpClientFactory) : HtmlConnectorBase(httpClientFactory)
{
    public const string ConnectorKey = "generic-selector";

    public override string Key => ConnectorKey;

    public override async Task<IReadOnlyList<ScrapedAssignment>> FetchAsync(Broker broker, CancellationToken ct)
    {
        var listResults = await base.FetchAsync(broker, ct);

        var config = GetConfig(broker);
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
                var detailHtml = await httpClient.GetStringAsync(item.Url, ct);
                var detailDocument = await ParseHtmlAsync(detailHtml, ct);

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

    private static CssSelectorConfig GetConfig(Broker broker)
    {
        if (string.IsNullOrWhiteSpace(broker.SelectorConfigJson))
        {
            throw new InvalidOperationException(
                $"Broker '{broker.Name}' uses the generic-selector connector but has no SelectorConfigJson configured.");
        }

        return JsonSerializer.Deserialize<CssSelectorConfig>(broker.SelectorConfigJson)
            ?? throw new InvalidOperationException($"Could not parse SelectorConfigJson for broker '{broker.Name}'.");
    }

    protected override IReadOnlyList<ScrapedAssignment> Parse(Broker broker, IDocument document) =>
        CssSelectorParser.Parse(broker, document, GetConfig(broker));
}
